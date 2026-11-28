using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace QuickTranslateTR
{
    /// <summary>
    /// Low-level global keyboard hook that fires DoubleCtrlCPressed ONLY when
    /// the user presses the C key twice while holding down Ctrl.
    /// </summary>
    public sealed class KeyboardHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;

        private const int VK_LCONTROL = 0xA2;
        private const int VK_RCONTROL = 0xA3;
        private const int VK_CONTROL = 0x11;
        private const int VK_C = 0x43;

        private const int DoublePressTimeoutMs = 700;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private readonly LowLevelKeyboardProc _proc;
        private IntPtr _hookId = IntPtr.Zero;

        private bool _isCDown;
        private int _cPressCountWhileCtrlHeld;
        private long _lastCPressTimestampMs;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public event EventHandler DoubleCtrlCPressed;

        public KeyboardHook()
        {
            _proc = HookCallback;
        }

        public void Start()
        {
            if (_hookId != IntPtr.Zero) return;

            using (var curProcess = Process.GetCurrentProcess())
            using (var curModule = curProcess.MainModule)
            {
                IntPtr moduleHandle = curModule != null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;
                _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, moduleHandle, 0);
            }
        }

        private static bool IsCtrlCurrentlyDown()
        {
            return (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0
                || (GetAsyncKeyState(VK_LCONTROL) & 0x8000) != 0
                || (GetAsyncKeyState(VK_RCONTROL) & 0x8000) != 0;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                bool isKeyDown = (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN);
                bool isKeyUp = (msg == WM_KEYUP || msg == WM_SYSKEYUP);

                if (isKeyDown || isKeyUp)
                {
                    var info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int vk = (int)info.vkCode;

                    if (vk == VK_LCONTROL || vk == VK_RCONTROL || vk == VK_CONTROL)
                    {
                        if (isKeyUp)
                        {
                            // Reset sequence as soon as Ctrl is released so it only triggers
                            // when C is pressed twice while holding Ctrl.
                            _cPressCountWhileCtrlHeld = 0;
                        }
                    }
                    else if (vk == VK_C)
                    {
                        if (isKeyDown)
                        {
                            // Ignore OS key auto-repeat while C is held down
                            if (!_isCDown)
                            {
                                _isCDown = true;

                                if (IsCtrlCurrentlyDown())
                                {
                                    long now = _clock.ElapsedMilliseconds;
                                    if (_cPressCountWhileCtrlHeld == 1 && (now - _lastCPressTimestampMs) <= DoublePressTimeoutMs)
                                    {
                                        _cPressCountWhileCtrlHeld = 0;
                                        _lastCPressTimestampMs = 0;

                                        var handler = DoubleCtrlCPressed;
                                        if (handler != null)
                                        {
                                            handler(this, EventArgs.Empty);
                                        }
                                    }
                                    else
                                    {
                                        _cPressCountWhileCtrlHeld = 1;
                                        _lastCPressTimestampMs = now;
                                    }
                                }
                                else
                                {
                                    _cPressCountWhileCtrlHeld = 0;
                                }
                            }
                        }
                        else if (isKeyUp)
                        {
                            _isCDown = false;
                        }
                    }
                    else if (isKeyDown)
                    {
                        // Any other key pressed breaks the Ctrl+C+C sequence
                        _cPressCountWhileCtrlHeld = 0;
                    }
                }
            }

            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }
    }
}
