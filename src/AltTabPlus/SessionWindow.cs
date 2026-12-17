using System;
using System.Windows.Forms;

namespace AltTabPlus
{
    /// <summary>
    /// 隐藏的顶层窗口：只用于注册 WTS 会话通知（锁屏 / 解锁 / 控制台重连）。
    ///
    /// 为什么必须是顶层窗口：WTSRegisterSessionNotification 需要一个常规窗口句柄来接收
    /// WM_WTSSESSION_CHANGE，message-only 窗口（HWND_MESSAGE）无法可靠收到该广播。
    ///
    /// 该窗口全程不可见（样式里不含 WS_VISIBLE），并带 WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE，
    /// 因此不会出现在任务栏或 Alt+Tab 列表，也不会被任何操作激活。
    ///
    /// 类名交给 WinForms 自动注册，不手工指定系统类名——历史坑：手工指定 "STATIC"
    /// 会与 WinForms 内部给控件使用的系统类名撞车，注册时抛 Win32 1410「类已存在」。
    /// </summary>
    internal sealed class SessionWindow : NativeWindow
    {
        private readonly Action _onLock;
        private readonly Action _onUnlock;

        public SessionWindow(Action onLock, Action onUnlock)
        {
            _onLock = onLock;
            _onUnlock = onUnlock;

            var cp = new CreateParams();
            cp.Caption = "AltTabPlusSessionWnd";
            // 不设 Parent —— 顶层窗口；不含 WS_VISIBLE —— 始终不可见
            cp.Style = 0;
            cp.ExStyle = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            CreateHandle(cp);

            try
            {
                Native.WTSRegisterSessionNotification(Handle, Native.NOTIFY_FOR_THIS_SESSION);
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_WTSSESSION_CHANGE)
            {
                int code = m.WParam.ToInt32();
                try
                {
                    if (code == Native.WTS_SESSION_LOCK)
                    {
                        if (_onLock != null) _onLock();
                    }
                    else if (code == Native.WTS_SESSION_UNLOCK
                        || code == Native.WTS_CONSOLE_CONNECT
                        || code == Native.WTS_SESSION_LOGON)
                    {
                        if (_onUnlock != null) _onUnlock();
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        /// <summary>注销会话通知并销毁窗口。</summary>
        public void Destroy()
        {
            try { if (Handle != IntPtr.Zero) Native.WTSUnRegisterSessionNotification(Handle); } catch { }
            try { DestroyHandle(); } catch { }
        }
    }
}
