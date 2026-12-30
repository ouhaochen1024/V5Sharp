using System.Diagnostics;

namespace V5Sharp.Core;

/// <summary>
/// 省资源模式：非前台实例降低进程优先级（BelowNormal），前台实例与切回前台后恢复 Normal。
/// 焦点不在任何实例上时沿用最近一次激活的实例（避免切换程序时全部实例来回抖动）。
/// 只改优先级，不改画质/帧率等游戏内配置。
/// </summary>
public sealed class EcoPolicy
{
    private readonly Dictionary<(int Ordinal, int Pid), bool> _applied = new();
    private int _lastFocusedOrdinal;

    /// <summary>是否有已经下调过优先级的实例（关闭开关后要恢复一次）</summary>
    public bool HasApplied => _applied.Count > 0;

    public void Reset()
    {
        foreach (var kv in _applied)
            if (kv.Value) TrySetPriority(kv.Key.Pid, low: false);
        _applied.Clear();
        _lastFocusedOrdinal = 0;
    }

    /// <summary>按当前焦点套用优先级策略，返回本轮实际改了优先级的进程数</summary>
    public int Apply(IReadOnlyList<Instance> instances, bool enabled, int foregroundPid)
    {
        var running = new List<Instance>();
        foreach (var i in instances)
            if (i.IsRunning) running.Add(i);

        if (!enabled)
        {
            if (_applied.Count == 0) return 0;
            int restored = 0;
            foreach (var kv in _applied)
                if (kv.Value && TrySetPriority(kv.Key.Pid, low: false)) restored++;
            _applied.Clear();
            return restored;
        }

        if (running.Count == 0)
        {
            _applied.Clear();
            _lastFocusedOrdinal = 0;
            return 0;
        }

        // 清理已退出的实例记录
        if (_applied.Count > 0)
        {
            var stale = new List<(int, int)>();
            foreach (var key in _applied.Keys)
            {
                bool alive = false;
                foreach (var i in running)
                    if (i.Ordinal == key.Ordinal && i.Pid == key.Pid) { alive = true; break; }
                if (!alive) stale.Add(key);
            }
            foreach (var k in stale) _applied.Remove(k);
        }

        int focusedOrdinal = 0;
        foreach (var i in running)
            if (i.Pid == foregroundPid) { focusedOrdinal = i.Ordinal; break; }
        if (focusedOrdinal != 0) _lastFocusedOrdinal = focusedOrdinal;

        bool lastAlive = false;
        foreach (var i in running)
            if (i.Ordinal == _lastFocusedOrdinal) { lastAlive = true; break; }
        if (!lastAlive) _lastFocusedOrdinal = running[0].Ordinal;

        int changed = 0;
        foreach (var i in running)
        {
            bool wantLow = i.Ordinal != _lastFocusedOrdinal;
            var key = (i.Ordinal, i.Pid);
            if (_applied.TryGetValue(key, out bool wasLow) && wasLow == wantLow) continue;
            if (TrySetPriority(i.Pid, wantLow))
            {
                _applied[key] = wantLow;
                changed++;
            }
        }
        return changed;
    }

    private static bool TrySetPriority(int pid, bool low)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            var want = low ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
            if (p.PriorityClass == want) return true;
            p.PriorityClass = want;
            return true;
        }
        catch { return false; }
    }
}
