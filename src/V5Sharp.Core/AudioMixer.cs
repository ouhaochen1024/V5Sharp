using System.Runtime.InteropServices;

namespace V5Sharp.Core;

/// <summary>
/// 按进程调节系统音量（Windows Core Audio / WASAPI 会话音量）。
/// 每个实例的音频会话在默认播放设备上独立存在，改一个不影响其它实例，也不动系统总音量。
/// 程序刚启动、还没出声时可能还没有音频会话——调用返回 0，调用方下一轮再试即可。
/// </summary>
public static class AudioMixer
{
    private const int CLSCTX_ALL = 23;
    private const int eRender = 0;
    private const int eConsole = 0;

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object? iface);
        [PreserveSig] int OpenPropertyStore(uint access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string? id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        // IAudioSessionManager
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, uint flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, uint flags, out IntPtr simpleVolume);
        // IAudioSessionManager2
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator? enumerator);
        [PreserveSig] int RegisterSessionNotification(IntPtr notification);
        [PreserveSig] int UnregisterSessionNotification(IntPtr notification);
        [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionId, IntPtr notification);
        [PreserveSig] int UnregisterDuckNotification(IntPtr notification);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl2? session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string? name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string? path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);
        [PreserveSig] int GetGroupingParam(out Guid p);
        [PreserveSig] int SetGroupingParam(ref Guid p, ref Guid ctx);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr n);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr n);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string? id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string? id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid eventContext);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    /// <summary>枚举默认播放设备上的全部音频会话：进程号 + 当前音量（0..1）</summary>
    public static List<(int Pid, float Volume, bool Muted)> ListSessions()
    {
        var result = new List<(int, float, bool)>();
        object? enumObj = null;
        IMMDevice? device = null;
        object? mgrObj = null;
        IAudioSessionEnumerator? sessions = null;
        try
        {
            enumObj = new MMDeviceEnumeratorComObject();
            var enumerator = (IMMDeviceEnumerator)enumObj;
            if (enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out device) != 0 || device is null) return result;

            Guid iid = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0 || mgrObj is not IAudioSessionManager2 mgr)
                return result;
            if (mgr.GetSessionEnumerator(out sessions) != 0 || sessions is null) return result;
            if (sessions.GetCount(out int count) != 0) return result;

            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl2? ctl = null;
                try
                {
                    if (sessions.GetSession(i, out ctl) != 0 || ctl is null) continue;
                    if (ctl.GetProcessId(out uint pid) != 0) continue;
                    if (ctl is not ISimpleAudioVolume vol) continue;
                    if (vol.GetMasterVolume(out float level) != 0) continue;
                    vol.GetMute(out bool muted);
                    result.Add(((int)pid, level, muted));
                }
                catch { /* 单个会话失效不影响其它会话 */ }
                finally { Release(ctl); }
            }
        }
        catch { /* 无音频设备 / COM 初始化失败：当作没有会话 */ }
        finally
        {
            Release(sessions);
            Release(mgrObj);
            Release(device);
            Release(enumObj);
        }
        return result;
    }

    /// <summary>
    /// 把指定进程在默认播放设备上的所有音频会话设到 volume（0..1）。
    /// 返回成功设置的会话数；0 表示该进程当前还没有音频会话（或没有音频设备）。
    /// </summary>
    public static int SetProcessVolume(int pid, float volume)
    {
        volume = Math.Clamp(volume, 0f, 1f);
        int applied = 0;
        object? enumObj = null;
        IMMDevice? device = null;
        object? mgrObj = null;
        IAudioSessionEnumerator? sessions = null;
        try
        {
            enumObj = new MMDeviceEnumeratorComObject();
            var enumerator = (IMMDeviceEnumerator)enumObj;
            if (enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out device) != 0 || device is null) return 0;

            Guid iid = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0 || mgrObj is not IAudioSessionManager2 mgr)
                return 0;
            if (mgr.GetSessionEnumerator(out sessions) != 0 || sessions is null) return 0;
            if (sessions.GetCount(out int count) != 0) return 0;

            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl2? ctl = null;
                try
                {
                    if (sessions.GetSession(i, out ctl) != 0 || ctl is null) continue;
                    if (ctl.GetProcessId(out uint spid) != 0 || spid != (uint)pid) continue;
                    if (ctl is not ISimpleAudioVolume vol) continue;
                    Guid ctx = Guid.Empty;
                    if (vol.SetMasterVolume(volume, ref ctx) == 0) applied++;
                }
                catch { /* 忽略单个会话的异常 */ }
                finally { Release(ctl); }
            }
        }
        catch { /* 无音频设备 / COM 不可用 */ }
        finally
        {
            Release(sessions);
            Release(mgrObj);
            Release(device);
            Release(enumObj);
        }
        return applied;
    }

    /// <summary>读取指定进程第一个音频会话的音量；没有会话返回 false</summary>
    public static bool TryGetProcessVolume(int pid, out float volume)
    {
        volume = 0f;
        foreach (var s in ListSessions())
        {
            if (s.Pid != pid) continue;
            volume = s.Volume;
            return true;
        }
        return false;
    }

    private static void Release(object? obj)
    {
        if (obj is null) return;
        try { if (Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj); }
        catch { /* 忽略 */ }
    }
}
