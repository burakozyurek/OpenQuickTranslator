using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QuickTranslateTR
{
    public sealed class LlmService : IDisposable
    {
        private readonly HttpClient _http;
        private readonly JavaScriptSerializer _json;

        public LlmService()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

            _http = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(30)
            };

            _json = new JavaScriptSerializer
            {
                MaxJsonLength = int.MaxValue
            };
        }

        public async Task<string> ExplainAsync(
            TranslationResult translation,
            LlmSettings settings,
            CancellationToken cancellationToken)
        {
            if (settings == null || !settings.HasApiKey)
            {
                throw new InvalidOperationException("No LLM API key is configured.");
            }

            string prompt = BuildPrompt(translation, settings);
            string provider = (settings.Provider ?? "Gemini").Trim();
            string model = string.IsNullOrWhiteSpace(settings.Model)
                ? LlmSettings.GetDefaultModel(provider)
                : settings.Model.Trim();

            if (string.Equals(provider, "Gemini", StringComparison.OrdinalIgnoreCase))
            {
                return await CallGeminiAsync(settings.ApiKey.Trim(), model, prompt, cancellationToken).ConfigureAwait(false);
            }

            if (string.Equals(provider, "Anthropic", StringComparison.OrdinalIgnoreCase))
            {
                return await CallAnthropicAsync(settings.ApiKey.Trim(), model, prompt, cancellationToken).ConfigureAwait(false);
            }

            string endpoint = "https://api.openai.com/v1/chat/completions";
            if (string.Equals(provider, "OpenAI-Compatible", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(settings.CustomEndpoint))
            {
                endpoint = settings.CustomEndpoint.Trim();
            }

            return await CallOpenAiCompatibleAsync(endpoint, settings.ApiKey.Trim(), model, prompt, cancellationToken).ConfigureAwait(false);
        }

        private static string BuildPrompt(TranslationResult translation, LlmSettings settings)
        {
            bool sendOriginal = settings == null || settings.SendOriginalText;
            string originalText = (translation != null ? translation.OriginalText : string.Empty) ?? string.Empty;
            string translatedText = (translation != null ? translation.PrimaryTranslation : string.Empty) ?? string.Empty;
            string inputText = sendOriginal ? originalText : (string.IsNullOrWhiteSpace(translatedText) ? originalText : translatedText);

            bool isSingleWord = translation != null && translation.IsSingleWord;
            bool isBioMed = translation != null && translation.HasEmphasizedCategory;

            var sb = new StringBuilder();
            if (isSingleWord)
            {
                sb.AppendLine("Explain the following word clearly and concisely in plain text (no markdown asterisks or headings).");
                sb.AppendLine("Word: " + inputText);
                if (isBioMed)
                {
                    sb.AppendLine("Categories: " + string.Join(", ", translation.EmphasizedCategories));
                    sb.AppendLine("Emphasize its Biology / Medical / Physiology meaning and context.");
                }
                sb.AppendLine("Include: 1) Core meaning and nuance, 2) Key context or common usage, 3) One short example sentence. Keep it under 120 words.");
            }
            else
            {
                sb.AppendLine("Explain the following sentence/phrase clearly and concisely in plain text (no markdown asterisks or headings).");
                sb.AppendLine("Text: " + inputText);
                sb.AppendLine("Explain the overall meaning, any idioms, technical terms, or grammar nuances. Keep it under 140 words.");
            }

            return sb.ToString();
        }

        private async Task<string> CallGeminiAsync(string apiKey, string model, string prompt, CancellationToken cancellationToken)
        {
            string url = "https://generativelanguage.googleapis.com/v1beta/models/" +
                         Uri.EscapeDataString(model) + ":generateContent?key=" + Uri.EscapeDataString(apiKey);

            var payload = new Dictionary<string, object>
            {
                {
                    "contents", new object[]
                    {
                        new Dictionary<string, object>
                        {
                            {
                                "parts", new object[]
                                {
                                    new Dictionary<string, object> { { "text", prompt } }
                                }
                            }
                        }
                    }
                }
            };

            string jsonBody = _json.Serialize(payload);
            using (var request = new HttpRequestMessage(HttpMethod.Post, url))
            {
                request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new Exception("Gemini API error (" + (int)response.StatusCode + "): " + ExtractErrorMessage(body));
                    }

                    var root = _json.DeserializeObject(body) as Dictionary<string, object>;
                    var candidates = root != null && root.ContainsKey("candidates") ? root["candidates"] as object[] : null;
                    if (candidates != null && candidates.Length > 0)
                    {
                        var first = candidates[0] as Dictionary<string, object>;
                        var content = first != null && first.ContainsKey("content") ? first["content"] as Dictionary<string, object> : null;
                        var parts = content != null && content.ContainsKey("parts") ? content["parts"] as object[] : null;
                        if (parts != null && parts.Length > 0)
                        {
                            var sb = new StringBuilder();
                            foreach (var pObj in parts)
                            {
                                var p = pObj as Dictionary<string, object>;
                                if (p != null && p.ContainsKey("text") && p["text"] is string)
                                {
                                    sb.Append((string)p["text"]);
                                }
                            }
                            string result = sb.ToString().Trim();
                            if (!string.IsNullOrEmpty(result)) return result;
                        }
                    }

                    throw new Exception("Empty response from Gemini API.");
                }
            }
        }

        private async Task<string> CallOpenAiCompatibleAsync(string endpoint, string apiKey, string model, string prompt, CancellationToken cancellationToken)
        {
            var payload = new Dictionary<string, object>
            {
                { "model", model },
                {
                    "messages", new object[]
                    {
                        new Dictionary<string, object>
                        {
                            { "role", "system" },
                            { "content", "You are a helpful, concise dictionary and language tutor who explains words and sentences clearly." }
                        },
                        new Dictionary<string, object>
                        {
                            { "role", "user" },
                            { "content", prompt }
                        }
                    }
                },
                { "temperature", 0.3 }
            };

            string jsonBody = _json.Serialize(payload);
            using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new Exception("LLM API error (" + (int)response.StatusCode + "): " + ExtractErrorMessage(body));
                    }

                    var root = _json.DeserializeObject(body) as Dictionary<string, object>;
                    var choices = root != null && root.ContainsKey("choices") ? root["choices"] as object[] : null;
                    if (choices != null && choices.Length > 0)
                    {
                        var first = choices[0] as Dictionary<string, object>;
                        var message = first != null && first.ContainsKey("message") ? first["message"] as Dictionary<string, object> : null;
                        if (message != null && message.ContainsKey("content") && message["content"] is string)
                        {
                            string text = ((string)message["content"]).Trim();
                            if (!string.IsNullOrEmpty(text)) return text;
                        }
                    }

                    throw new Exception("Empty response from LLM API.");
                }
            }
        }

        private async Task<string> CallAnthropicAsync(string apiKey, string model, string prompt, CancellationToken cancellationToken)
        {
            const string endpoint = "https://api.anthropic.com/v1/messages";
            var payload = new Dictionary<string, object>
            {
                { "model", model },
                { "max_tokens", 400 },
                {
                    "messages", new object[]
                    {
                        new Dictionary<string, object>
                        {
                            { "role", "user" },
                            { "content", prompt }
                        }
                    }
                }
            };

            string jsonBody = _json.Serialize(payload);
            using (var request = new HttpRequestMessage(HttpMethod.Post, endpoint))
            {
                request.Headers.Add("x-api-key", apiKey);
                request.Headers.Add("anthropic-version", "2023-06-01");
                request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new Exception("Anthropic API error (" + (int)response.StatusCode + "): " + ExtractErrorMessage(body));
                    }

                    var root = _json.DeserializeObject(body) as Dictionary<string, object>;
                    var content = root != null && root.ContainsKey("content") ? root["content"] as object[] : null;
                    if (content != null && content.Length > 0)
                    {
                        var sb = new StringBuilder();
                        foreach (var cObj in content)
                        {
                            var block = cObj as Dictionary<string, object>;
                            if (block != null && block.ContainsKey("text") && block["text"] is string)
                            {
                                sb.Append((string)block["text"]);
                            }
                        }
                        string text = sb.ToString().Trim();
                        if (!string.IsNullOrEmpty(text)) return text;
                    }

                    throw new Exception("Empty response from Anthropic API.");
                }
            }
        }

        private string ExtractErrorMessage(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "Unknown error";
            try
            {
                var root = _json.DeserializeObject(body) as Dictionary<string, object>;
                if (root != null && root.ContainsKey("error"))
                {
                    var errDict = root["error"] as Dictionary<string, object>;
                    if (errDict != null && errDict.ContainsKey("message") && errDict["message"] is string)
                    {
                        return (string)errDict["message"];
                    }
                    if (root["error"] is string)
                    {
                        return (string)root["error"];
                    }
                }
            }
            catch { }

            return body.Length > 180 ? body.Substring(0, 180) + "..." : body;
        }

        public void Dispose()
        {
            _http.Dispose();
        }
    }
}
