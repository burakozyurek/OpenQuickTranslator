using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QuickTranslateTR
{
    public sealed class MeaningGroup
    {
        public string Category { get; set; }
        public bool IsEmphasized { get; set; }
        public List<MeaningEntry> Entries { get; set; }

        public MeaningGroup()
        {
            Entries = new List<MeaningEntry>();
        }
    }

    public sealed class MeaningEntry
    {
        public string Meaning { get; set; }
        public string Detail { get; set; }
    }

    public sealed class TranslationResult
    {
        public string OriginalText { get; set; }
        public string PrimaryTranslation { get; set; }
        public string SourceLabel { get; set; }
        public string DetectedLanguage { get; set; }
        public bool IsSingleWord { get; set; }
        public string TurengUrl { get; set; }
        public string Notice { get; set; }
        public string ErrorMessage { get; set; }
        public List<string> EmphasizedCategories { get; set; }
        public List<MeaningGroup> OtherMeanings { get; set; }

        public bool HasEmphasizedCategory
        {
            get { return EmphasizedCategories != null && EmphasizedCategories.Count > 0; }
        }

        public TranslationResult()
        {
            EmphasizedCategories = new List<string>();
            OtherMeanings = new List<MeaningGroup>();
        }
    }

    public sealed class TranslationService : IDisposable
    {
        private readonly HttpClient _http;
        private readonly JavaScriptSerializer _json;

        private static readonly char[] EdgeTrimChars = new[]
        {
            ' ', '\t', '\r', '\n', '.', ',', ';', ':', '!', '?', '"', '\'',
            '(', ')', '[', ']', '{', '}', '«', '»', '“', '”', '‘', '’', '—', '–'
        };

        public TranslationService()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };

            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(10)
            };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36");
            _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9,tr;q=0.8");

            _json = new JavaScriptSerializer
            {
                MaxJsonLength = int.MaxValue
            };
        }

        public static bool IsSingleWord(string text, out string cleanedWord)
        {
            cleanedWord = string.Empty;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string trimmed = text.Trim();
            string[] tokens = Regex.Split(trimmed, @"\s+")
                                   .Where(t => !string.IsNullOrWhiteSpace(t))
                                   .ToArray();

            if (tokens.Length != 1) return false;

            string candidate = tokens[0].Trim(EdgeTrimChars);
            if (string.IsNullOrWhiteSpace(candidate)) return false;

            // Avoid treating URLs as single dictionary words
            if (candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                candidate.Contains("://"))
            {
                return false;
            }

            cleanedWord = candidate;
            return true;
        }

        public async Task<TranslationResult> TranslateAsync(string rawText, CancellationToken cancellationToken)
        {
            string trimmed = (rawText ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return new TranslationResult
                {
                    ErrorMessage = "Clipboard does not contain text."
                };
            }

            string singleWord;
            if (IsSingleWord(trimmed, out singleWord))
            {
                return await TranslateSingleWordAsync(singleWord, cancellationToken).ConfigureAwait(false);
            }

            return await TranslateWithGoogleAsync(trimmed, false, cancellationToken).ConfigureAwait(false);
        }

        private async Task<TranslationResult> TranslateSingleWordAsync(string word, CancellationToken cancellationToken)
        {
            string turengUrl = "https://tureng.com/en/turkish-english/" + Uri.EscapeDataString(word.ToLowerInvariant());

            // 1. Try Tureng first as requested for single words
            bool turengChallenge = false;
            try
            {
                var turengResult = await FetchFromTurengAsync(word, turengUrl, cancellationToken).ConfigureAwait(false);
                if (turengResult != null && !string.IsNullOrWhiteSpace(turengResult.PrimaryTranslation))
                {
                    return turengResult;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TurengChallengeException)
            {
                // Cloudflare browser verification challenge on tureng.com — fall back cleanly
                turengChallenge = true;
            }
            catch
            {
                // Network or parse issue with Tureng — fall back to Google Dictionary
            }

            var fallbackTask = TranslateWithGoogleAsync(word, true, cancellationToken);
            var categoryTask = DetectEmphasizedCategoriesAsync(word, cancellationToken);

            await Task.WhenAll(fallbackTask, categoryTask).ConfigureAwait(false);

            var fallbackResult = fallbackTask.Result;
            fallbackResult.IsSingleWord = true;
            fallbackResult.TurengUrl = turengUrl;
            fallbackResult.SourceLabel = "GOOGLE DICT (TURENG FALLBACK)";
            if (turengChallenge)
            {
                fallbackResult.Notice = "Tureng requested browser verification; showing dictionary meanings via fallback.";
            }

            if (categoryTask.Result != null && categoryTask.Result.Count > 0)
            {
                fallbackResult.EmphasizedCategories = categoryTask.Result;
            }

            return fallbackResult;
        }

        private static string MatchEmphasizedCategory(string category)
        {
            if (string.IsNullOrWhiteSpace(category)) return null;
            string c = category.Trim();

            if (c.IndexOf("Biology", StringComparison.OrdinalIgnoreCase) >= 0 ||
                c.IndexOf("Biyoloji", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Biology";

            if (c.IndexOf("Medical", StringComparison.OrdinalIgnoreCase) >= 0 ||
                c.IndexOf("Medicine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                c.IndexOf("Tıp", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Medical";

            if (c.IndexOf("Physiology", StringComparison.OrdinalIgnoreCase) >= 0 ||
                c.IndexOf("Fizyoloji", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Physiology";

            return null;
        }

        private async Task<List<string>> DetectEmphasizedCategoriesAsync(string word, CancellationToken cancellationToken)
        {
            var matched = new List<string>();
            try
            {
                string clCategories = string.Join("|", new[]
                {
                    "Category:en:Biology",
                    "Category:en:Cytology",
                    "Category:en:Genetics",
                    "Category:en:Biochemistry",
                    "Category:en:Anatomy",
                    "Category:en:Medicine",
                    "Category:en:Pathology",
                    "Category:en:Pharmacology",
                    "Category:en:Immunology",
                    "Category:en:Surgery",
                    "Category:en:Physiology",
                    "Category:en:Neuroscience",
                    "Category:en:Endocrinology"
                });

                string url = "https://en.wiktionary.org/w/api.php?action=query&prop=categories&titles=" +
                             Uri.EscapeDataString(word.ToLowerInvariant()) +
                             "&clcategories=" + Uri.EscapeDataString(clCategories) +
                             "&format=json";

                using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(2500));
                    using (var response = await _http.GetAsync(url, timeoutCts.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode) return matched;
                        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var root = _json.DeserializeObject(json) as Dictionary<string, object>;
                        if (root == null || !root.ContainsKey("query")) return matched;
                        var query = root["query"] as Dictionary<string, object>;
                        if (query == null || !query.ContainsKey("pages")) return matched;
                        var pages = query["pages"] as Dictionary<string, object>;
                        if (pages == null) return matched;

                        bool hasBio = false, hasMed = false, hasPhys = false;

                        foreach (var kv in pages)
                        {
                            var page = kv.Value as Dictionary<string, object>;
                            if (page == null || !page.ContainsKey("categories")) continue;
                            var cats = page["categories"] as object[];
                            if (cats == null) continue;

                            foreach (var catObj in cats)
                            {
                                var catDict = catObj as Dictionary<string, object>;
                                if (catDict == null || !catDict.ContainsKey("title")) continue;
                                string title = catDict["title"] as string ?? string.Empty;

                                if (title.EndsWith(":Biology", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Cytology", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Genetics", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Biochemistry", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Anatomy", StringComparison.OrdinalIgnoreCase))
                                    hasBio = true;

                                if (title.EndsWith(":Medicine", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Pathology", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Pharmacology", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Immunology", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Surgery", StringComparison.OrdinalIgnoreCase))
                                    hasMed = true;

                                if (title.EndsWith(":Physiology", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Neuroscience", StringComparison.OrdinalIgnoreCase) ||
                                    title.EndsWith(":Endocrinology", StringComparison.OrdinalIgnoreCase))
                                    hasPhys = true;
                            }
                        }

                        if (hasBio) matched.Add("Biology");
                        if (hasMed) matched.Add("Medical");
                        if (hasPhys) matched.Add("Physiology");
                    }
                }
            }
            catch
            {
                // Best-effort category detection; never fail translation
            }
            return matched;
        }

        private async Task<TranslationResult> FetchFromTurengAsync(string word, string turengUrl, CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, turengUrl))
            using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
            {
                string html = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                if ((int)response.StatusCode == 403 ||
                    html.IndexOf("_cf_chl_opt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    html.IndexOf("Just a moment...", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    throw new TurengChallengeException();
                }

                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                return ParseTurengHtml(word, turengUrl, html);
            }
        }

        private static TranslationResult ParseTurengHtml(string word, string turengUrl, string html)
        {
            // Tureng renders English -> Turkish entries inside <table ... searchResultsTable ...>
            // Rows have <td class="hidden-xs">Category</td>, <td class="en tm"><a>English</a><i>pos</i></td>, <td class="tr ts"><a>Turkish</a></td>
            var tableMatch = Regex.Match(html, @"<table[^>]*class=""[^""]*searchResultsTable[^""]*""[^>]*>(.*?)</table>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            if (!tableMatch.Success)
            {
                return null;
            }

            string tableHtml = tableMatch.Groups[1].Value;
            var rowMatches = Regex.Matches(tableHtml, @"<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase);

            var groups = new Dictionary<string, MeaningGroup>(StringComparer.OrdinalIgnoreCase);
            var groupOrder = new List<MeaningGroup>();
            var seenMeanings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string primary = null;

            foreach (Match row in rowMatches)
            {
                string rowHtml = row.Groups[1].Value;

                var trCell = Regex.Match(rowHtml, @"<td[^>]*class=""[^""]*\btr\b[^""]*""[^>]*>(.*?)</td>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);
                var enCell = Regex.Match(rowHtml, @"<td[^>]*class=""[^""]*\ben\b[^""]*""[^>]*>(.*?)</td>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                if (!trCell.Success || !enCell.Success) continue;

                string trText = CleanHtmlText(trCell.Groups[1].Value);
                string enText = CleanHtmlText(enCell.Groups[1].Value);

                if (string.IsNullOrWhiteSpace(trText)) continue;

                // Category is typically in the second <td> (class="hidden-xs")
                string category = "General";
                var catMatch = Regex.Match(rowHtml, @"<td[^>]*class=""[^""]*hidden-xs[^""]*""[^>]*>(.*?)</td>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);
                if (catMatch.Success)
                {
                    string cat = CleanHtmlText(catMatch.Groups[1].Value);
                    if (!string.IsNullOrWhiteSpace(cat) && !Regex.IsMatch(cat, @"^\d+$"))
                    {
                        category = cat;
                    }
                }

                if (primary == null)
                {
                    primary = trText;
                }

                string dedupeKey = category + "|" + trText;
                if (!seenMeanings.Add(dedupeKey)) continue;

                MeaningGroup group;
                if (!groups.TryGetValue(category, out group))
                {
                    group = new MeaningGroup
                    {
                        Category = category,
                        IsEmphasized = MatchEmphasizedCategory(category) != null
                    };
                    groups[category] = group;
                    groupOrder.Add(group);
                }

                if (group.Entries.Count < 12)
                {
                    group.Entries.Add(new MeaningEntry
                    {
                        Meaning = trText,
                        Detail = string.Equals(enText, word, StringComparison.OrdinalIgnoreCase) ? string.Empty : enText
                    });
                }

                if (groupOrder.Sum(g => g.Entries.Count) >= 40) break;
            }

            if (string.IsNullOrWhiteSpace(primary))
            {
                return null;
            }

            // Move emphasized (Biology, Medical, Physiology) categories to the top
            var orderedGroups = groupOrder
                .OrderByDescending(g => g.IsEmphasized)
                .ToList();

            var emphasizedCats = orderedGroups
                .Where(g => g.IsEmphasized)
                .Select(g => MatchEmphasizedCategory(g.Category))
                .Where(c => !string.IsNullOrEmpty(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new TranslationResult
            {
                OriginalText = word,
                PrimaryTranslation = primary,
                SourceLabel = "TURENG",
                DetectedLanguage = "EN → TR",
                IsSingleWord = true,
                TurengUrl = turengUrl,
                EmphasizedCategories = emphasizedCats,
                OtherMeanings = orderedGroups
            };
        }

        private static string CleanHtmlText(string fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return string.Empty;
            string noTags = Regex.Replace(fragment, @"<[^>]+>", " ");
            string decoded = WebUtility.HtmlDecode(noTags);
            return Regex.Replace(decoded, @"\s+", " ").Trim();
        }

        public async Task<string> TranslateTextToTurkishAsync(string text, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var res = await TranslateWithGoogleAsync(text.Trim(), false, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(res.ErrorMessage) || string.IsNullOrWhiteSpace(res.PrimaryTranslation))
            {
                return text;
            }
            return res.PrimaryTranslation;
        }

        private async Task<TranslationResult> TranslateWithGoogleAsync(string text, bool includeDictionary, CancellationToken cancellationToken)
        {
            string queryText = text.Length > 4500 ? text.Substring(0, 4500) : text;

            var primary = await TranslateWithGoogleClientAsync(text, queryText, "gtx", includeDictionary, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(primary.ErrorMessage))
            {
                return primary;
            }

            // Fallback to dict-chrome-ex client if gtx returns an unexpected or rate-limited response
            return await TranslateWithGoogleClientAsync(text, queryText, "dict-chrome-ex", includeDictionary, cancellationToken).ConfigureAwait(false);
        }

        private async Task<TranslationResult> TranslateWithGoogleClientAsync(
            string originalText,
            string queryText,
            string client,
            bool includeDictionary,
            CancellationToken cancellationToken)
        {
            string dtParams = includeDictionary ? "dt=t&dt=bd" : "dt=t";
            string url = "https://translate.googleapis.com/translate_a/single?client=" +
                         Uri.EscapeDataString(client) + "&sl=auto&tl=tr&" + dtParams;

            try
            {
                using (var content = new StringContent(
                    "q=" + Uri.EscapeDataString(queryText),
                    Encoding.UTF8,
                    "application/x-www-form-urlencoded"))
                using (var response = await _http.PostAsync(url, content, cancellationToken).ConfigureAwait(false))
                {
                    int statusCode = (int)response.StatusCode;
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                    if (body != null && body.StartsWith(")]}'", StringComparison.Ordinal))
                    {
                        int nl = body.IndexOf('\n');
                        if (nl >= 0) body = body.Substring(nl + 1);
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        return new TranslationResult
                        {
                            OriginalText = originalText,
                            SourceLabel = "GOOGLE TRANSLATE",
                            ErrorMessage = "Google Translate HTTP " + statusCode
                        };
                    }

                    return ParseGoogleResponse(originalText, body, includeDictionary);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new TranslationResult
                {
                    OriginalText = originalText,
                    SourceLabel = "GOOGLE TRANSLATE",
                    ErrorMessage = "Translation failed: " + ex.Message
                };
            }
        }

        private TranslationResult ParseGoogleResponse(string originalText, string jsonBody, bool includeDictionary)
        {
            object parsed = null;
            try
            {
                parsed = _json.DeserializeObject(jsonBody);
            }
            catch { }

            var dictRoot = parsed as Dictionary<string, object>;
            if (dictRoot != null)
            {
                return ParseGoogleObjectResponse(originalText, dictRoot, includeDictionary);
            }

            var root = parsed as object[];
            if (root == null || root.Length == 0)
            {
                return new TranslationResult
                {
                    OriginalText = originalText,
                    SourceLabel = "GOOGLE TRANSLATE",
                    ErrorMessage = "Unexpected response from Google Translate."
                };
            }

            var translatedBuilder = new StringBuilder();
            var sentences = root[0] as object[];
            if (sentences != null)
            {
                foreach (var item in sentences)
                {
                    var seg = item as object[];
                    if (seg != null && seg.Length > 0 && seg[0] is string)
                    {
                        translatedBuilder.Append((string)seg[0]);
                    }
                }
            }

            string detectedLang = "AUTO";
            if (root.Length > 2 && root[2] is string && !string.IsNullOrWhiteSpace((string)root[2]))
            {
                detectedLang = ((string)root[2]).ToUpperInvariant();
            }

            var result = new TranslationResult
            {
                OriginalText = originalText,
                PrimaryTranslation = translatedBuilder.ToString().Trim(),
                SourceLabel = includeDictionary ? "GOOGLE DICTIONARY" : "GOOGLE TRANSLATE",
                DetectedLanguage = detectedLang + " → TR",
                IsSingleWord = includeDictionary
            };

            if (includeDictionary && root.Length > 1)
            {
                var dictSections = root[1] as object[];
                if (dictSections != null)
                {
                    foreach (var secObj in dictSections)
                    {
                        var sec = secObj as object[];
                        if (sec == null || sec.Length < 2) continue;

                        string pos = sec[0] as string;
                        if (string.IsNullOrWhiteSpace(pos)) pos = "Other";
                        pos = char.ToUpperInvariant(pos[0]) + pos.Substring(1);

                        var group = new MeaningGroup { Category = pos };

                        // sec[2] has rich entries: [meaning, [back_translations...], ...]
                        var detailedEntries = sec.Length > 2 ? sec[2] as object[] : null;
                        if (detailedEntries != null && detailedEntries.Length > 0)
                        {
                            foreach (var entryObj in detailedEntries.Take(12))
                            {
                                var entryArr = entryObj as object[];
                                if (entryArr == null || entryArr.Length == 0) continue;

                                string meaning = entryArr[0] as string;
                                if (string.IsNullOrWhiteSpace(meaning)) continue;

                                string detail = string.Empty;
                                if (entryArr.Length > 1)
                                {
                                    var backList = entryArr[1] as object[];
                                    if (backList != null)
                                    {
                                        var backTerms = backList.OfType<string>().Take(4).ToArray();
                                        if (backTerms.Length > 0)
                                        {
                                            detail = string.Join(", ", backTerms);
                                        }
                                    }
                                }

                                group.Entries.Add(new MeaningEntry
                                {
                                    Meaning = meaning,
                                    Detail = detail
                                });
                            }
                        }
                        else
                        {
                            // Fallback to sec[1] simple string array
                            var simpleTerms = sec[1] as object[];
                            if (simpleTerms != null)
                            {
                                foreach (var term in simpleTerms.OfType<string>().Take(12))
                                {
                                    group.Entries.Add(new MeaningEntry { Meaning = term, Detail = string.Empty });
                                }
                            }
                        }

                        if (group.Entries.Count > 0)
                        {
                            result.OtherMeanings.Add(group);
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(result.PrimaryTranslation))
            {
                result.ErrorMessage = "No translation found.";
            }

            return result;
        }

        private static TranslationResult ParseGoogleObjectResponse(
            string originalText,
            Dictionary<string, object> dictRoot,
            bool includeDictionary)
        {
            var sb = new StringBuilder();
            if (dictRoot.ContainsKey("sentences"))
            {
                var sentences = dictRoot["sentences"] as object[];
                if (sentences != null)
                {
                    foreach (var sObj in sentences)
                    {
                        var seg = sObj as Dictionary<string, object>;
                        if (seg != null && seg.ContainsKey("trans") && seg["trans"] is string)
                        {
                            sb.Append((string)seg["trans"]);
                        }
                    }
                }
            }

            string detected = "AUTO";
            if (dictRoot.ContainsKey("src") && dictRoot["src"] is string && !string.IsNullOrWhiteSpace((string)dictRoot["src"]))
            {
                detected = ((string)dictRoot["src"]).ToUpperInvariant();
            }

            var result = new TranslationResult
            {
                OriginalText = originalText,
                PrimaryTranslation = sb.ToString().Trim(),
                SourceLabel = includeDictionary ? "GOOGLE DICTIONARY" : "GOOGLE TRANSLATE",
                DetectedLanguage = detected + " → TR",
                IsSingleWord = includeDictionary
            };

            if (includeDictionary && dictRoot.ContainsKey("dict"))
            {
                var dictArr = dictRoot["dict"] as object[];
                if (dictArr != null)
                {
                    foreach (var dObj in dictArr)
                    {
                        var sec = dObj as Dictionary<string, object>;
                        if (sec == null) continue;
                        string pos = sec.ContainsKey("pos") && sec["pos"] is string ? (string)sec["pos"] : "Other";
                        if (string.IsNullOrWhiteSpace(pos)) pos = "Other";
                        pos = char.ToUpperInvariant(pos[0]) + pos.Substring(1);

                        var group = new MeaningGroup { Category = pos };
                        if (sec.ContainsKey("terms"))
                        {
                            var terms = sec["terms"] as object[];
                            if (terms != null)
                            {
                                foreach (var t in terms.OfType<string>().Take(12))
                                {
                                    group.Entries.Add(new MeaningEntry { Meaning = t, Detail = string.Empty });
                                }
                            }
                        }

                        if (group.Entries.Count > 0)
                        {
                            result.OtherMeanings.Add(group);
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(result.PrimaryTranslation))
            {
                result.ErrorMessage = "No translation found.";
            }

            return result;
        }

        public void Dispose()
        {
            _http.Dispose();
        }

        private sealed class TurengChallengeException : Exception { }
    }
}
