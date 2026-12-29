namespace V5Sharp.Core;

/// <summary>
/// 多开实例的音量策略（对应参考实现的多开音频设置）：
/// - 默认：所有窗口使用统一音量（Volume），不干预时完全不碰系统音量；
/// - 自动音量（AutoVolume）：当前激活的实例保持原音量，其余实例降到背景音量；
/// - 只保留一个声音（KeepOneSound）：只有当前激活的实例有声，其余静音（优先于自动音量）。
/// 焦点不在任何实例上时（例如切到浏览器），沿用最近一次激活的实例，避免声音忽大忽小。
/// </summary>
public sealed class AudioPolicy
{
    private readonly Dictionary<(int Ordinal, int Pid), float> _applied = new();
    private int _lastFocusedOrdinal;

    /// <summary>是否有已经写入过的音量（用于判断策略关闭后是否需要恢复一次）</summary>
    public bool HasApplied => _applied.Count > 0;

    /// <summary>清空已应用记录（下次会重新套用）；通常只在停止所有实例时调用</summary>
    public void Reset()
    {
        _applied.Clear();
        _lastFocusedOrdinal = 0;
    }

    /// <summary>当前策略是否会改动音量（用于让 UI 决定要不要每秒轮询）</summary>
    public static bool IsActive(WindowLayoutSettings s) =>
        s.AutoVolume || s.KeepOneSound || s.Volume != 100;

    /// <summary>
    /// 单个实例的目标音量（0..1）：激活与否 + 设置决定了它该是多少。
    /// 纯函数，便于单独验证。
    /// </summary>
    public static float EffectiveLevel(bool active, WindowLayoutSettings s)
    {
        float baseVol = Math.Clamp(s.Volume, 0, 100) / 100f;
        if (s.KeepOneSound) return active ? baseVol : 0f;
        if (s.AutoVolume) return active ? baseVol : baseVol * (Math.Clamp(s.BackgroundVolume, 0, 100) / 100f);
        return baseVol;
    }

    /// <summary>
    /// 按当前焦点套用音量策略。返回本轮实际写入的音频会话数。
    /// 音频会话尚未建立的实例会在后续轮询里自动补上。
    /// </summary>
    public int Apply(IReadOnlyList<Instance> instances, WindowLayoutSettings s, int foregroundPid)
    {
        var running = new List<Instance>();
        foreach (var i in instances)
            if (i.IsRunning) running.Add(i);

        if (running.Count == 0)
        {
            _applied.Clear();
            _lastFocusedOrdinal = 0;
            return 0;
        }

        // 清理已经退出的实例（序号 + PID 都不在运行列表里）
        if (_applied.Count > 0)
        {
            var stale = new List<(int, int)>();
            foreach (var key in _applied.Keys)
            {
                bool stillThere = false;
                foreach (var i in running)
                    if (i.Ordinal == key.Ordinal && i.Pid == key.Pid) { stillThere = true; break; }
                if (!stillThere) stale.Add(key);
            }
            foreach (var k in stale) _applied.Remove(k);
        }

        float baseVol = Math.Clamp(s.Volume, 0, 100) / 100f;
        bool policy = s.AutoVolume || s.KeepOneSound;

        // 默认配置（统一 100%、无自动策略）且从未干预过：完全不碰音量
        if (!policy && baseVol >= 0.999f && _applied.Count == 0) return 0;

        // 当前前台窗口属于哪个实例
        int focusedOrdinal = 0;
        foreach (var i in running)
        {
            if (i.Pid == foregroundPid) { focusedOrdinal = i.Ordinal; break; }
        }
        if (focusedOrdinal != 0) _lastFocusedOrdinal = focusedOrdinal;

        bool lastAlive = false;
        foreach (var i in running)
            if (i.Ordinal == _lastFocusedOrdinal) { lastAlive = true; break; }
        if (!lastAlive) _lastFocusedOrdinal = running[0].Ordinal;

        int written = 0;
        foreach (var i in running)
        {
            bool active = i.Ordinal == _lastFocusedOrdinal;
            float eff = EffectiveLevel(active, s);

            var key = (i.Ordinal, i.Pid);
            if (_applied.TryGetValue(key, out float last) && Math.Abs(last - eff) < 0.002f) continue;

            int n = AudioMixer.SetProcessVolume(i.Pid, eff);
            if (n > 0)
            {
                _applied[key] = eff;
                written += n;
            }
            // n == 0：该实例还没有音频会话（或没有音频设备），保持未应用状态，下一轮再试
        }
        return written;
    }
}
