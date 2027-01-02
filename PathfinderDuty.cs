// 探路者副本接口的现成封装，可以直接放进你的插件。用法见 https://github.com/JackyWilliam/findaway-api
// SPDX-License-Identifier: MIT
// Copyright (c) 2026 肥肥皇帝

using System;
using System.Numerics;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

/// <summary>在副本里叫探路者走到一点，探路者 0.5.6.0 起可用。都要在游戏主线程里调用。没装探路者时会返回原因，不会抛异常。</summary>
public sealed class PathfinderDuty : IDisposable
{
    private const string Missing = "没有安装探路者，或者没有启用";

    private readonly ICallGateSubscriber<Vector3, string> walkTo;
    private readonly ICallGateSubscriber<string> stop;
    private readonly ICallGateSubscriber<bool> walking;
    private readonly ICallGateSubscriber<string> status;
    private readonly ICallGateSubscriber<bool, string, object?> finished;

    // 正在走的这一趟是不是自己叫的
    private bool mine;

    /// <summary>你叫的那一趟结束了：到没到，和怎么结束的。想接着走，等下一帧再叫。</summary>
    public event Action<bool, string>? Finished;

    public PathfinderDuty(IDalamudPluginInterface pluginInterface)
    {
        walkTo = pluginInterface.GetIpcSubscriber<Vector3, string>("Pathfinder.Duty.WalkTo");
        stop = pluginInterface.GetIpcSubscriber<string>("Pathfinder.Duty.Stop");
        walking = pluginInterface.GetIpcSubscriber<bool>("Pathfinder.Duty.Walking");
        status = pluginInterface.GetIpcSubscriber<string>("Pathfinder.Duty.Status");

        finished = pluginInterface.GetIpcSubscriber<bool, string, object?>("Pathfinder.Duty.Finished");
        finished.Subscribe(OnFinished);
    }

    /// <summary>正在走，或者正在算路，不管谁叫的。</summary>
    public bool Walking => Look(walking.InvokeFunc, false);

    /// <summary>正在做什么，或者上一趟怎么结束的。给人看的，不要拿来判断。</summary>
    public string Status => Look(status.InvokeFunc, "");

    /// <summary>走到这一点，用世界坐标。正在走的时候再叫，就改去新的地方。</summary>
    /// <returns>走不了的原因，可以直接给玩家看；出发了为 null。</returns>
    public string? WalkTo(Vector3 position)
    {
        var why = Ask(() => walkTo.InvokeFunc(position));

        // 返回以后才算是自己的：改去别处时，前一趟的 Finished 在返回之前就来了。
        if (why is null) mine = true;

        return why;
    }

    /// <summary>停下。只停得了自己叫的那一趟。</summary>
    public string? Stop() => Ask(stop.InvokeFunc);

    private static string? Ask(Func<string> call)
    {
        try
        {
            return call() is { Length: > 0 } why ? why : null;
        }
        catch (IpcNotReadyError)
        {
            return Missing;
        }
    }

    private static T Look<T>(Func<T> call, T missing)
    {
        try
        {
            return call();
        }
        catch (IpcNotReadyError)
        {
            return missing;
        }
    }

    private void OnFinished(bool arrived, string how)
    {
        // 别的插件叫的，不归这里管。
        if (!mine) return;

        mine = false;
        Finished?.Invoke(arrived, how);
    }

    public void Dispose() => finished.Unsubscribe(OnFinished);
}
