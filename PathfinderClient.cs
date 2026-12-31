// 探路者接口的现成封装，可以直接放进你的插件。用法见 https://github.com/JackyWilliam/findaway-api
// SPDX-License-Identifier: MIT
// Copyright (c) 2026 肥肥皇帝

using System;
using System.Numerics;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

/// <summary>叫探路者赶路。都要在游戏主线程里调用。没装探路者时会返回原因，不会抛异常。</summary>
public sealed class PathfinderClient : IDisposable
{
    private const string Missing = "没有安装探路者，或者没有启用";

    private readonly ICallGateSubscriber<string> goToFlag;
    private readonly ICallGateSubscriber<uint, Vector3, string> goTo;
    private readonly ICallGateSubscriber<uint, Vector2, string> goToPoint;
    private readonly ICallGateSubscriber<uint, int, int, uint, string> goToPlot;
    private readonly ICallGateSubscriber<uint, string> goToWorld;
    private readonly ICallGateSubscriber<string> stop;

    private readonly ICallGateSubscriber<int> version;
    private readonly ICallGateSubscriber<bool> ready;
    private readonly ICallGateSubscriber<bool> travelling;
    private readonly ICallGateSubscriber<string> asker;
    private readonly ICallGateSubscriber<string> status;
    private readonly ICallGateSubscriber<string[]> steps;
    private readonly ICallGateSubscriber<int> step;
    private readonly ICallGateSubscriber<float> seconds;

    private readonly ICallGateSubscriber<bool, string, object?> finished;

    // 正在走的这一趟是不是自己叫的
    private bool mine;

    /// <summary>你叫的那一趟结束了：到没到，和怎么结束的。想接着走，等下一帧再叫。</summary>
    public event Action<bool, string>? Finished;

    public PathfinderClient(IDalamudPluginInterface pluginInterface)
    {
        goToFlag = pluginInterface.GetIpcSubscriber<string>("Pathfinder.GoToFlag");
        goTo = pluginInterface.GetIpcSubscriber<uint, Vector3, string>("Pathfinder.GoTo");
        goToPoint = pluginInterface.GetIpcSubscriber<uint, Vector2, string>("Pathfinder.GoToPoint");
        goToPlot = pluginInterface.GetIpcSubscriber<uint, int, int, uint, string>("Pathfinder.GoToPlot");
        goToWorld = pluginInterface.GetIpcSubscriber<uint, string>("Pathfinder.GoToWorld");
        stop = pluginInterface.GetIpcSubscriber<string>("Pathfinder.Stop");

        version = pluginInterface.GetIpcSubscriber<int>("Pathfinder.Version");
        ready = pluginInterface.GetIpcSubscriber<bool>("Pathfinder.Ready");
        travelling = pluginInterface.GetIpcSubscriber<bool>("Pathfinder.Travelling");
        asker = pluginInterface.GetIpcSubscriber<string>("Pathfinder.Asker");
        status = pluginInterface.GetIpcSubscriber<string>("Pathfinder.Status");
        steps = pluginInterface.GetIpcSubscriber<string[]>("Pathfinder.Steps");
        step = pluginInterface.GetIpcSubscriber<int>("Pathfinder.Step");
        seconds = pluginInterface.GetIpcSubscriber<float>("Pathfinder.Seconds");

        finished = pluginInterface.GetIpcSubscriber<bool, string, object?>("Pathfinder.Finished");
        finished.Subscribe(OnFinished);
    }

    /// <summary>接口版本；没装探路者为 0。</summary>
    public int Version => Look(version.InvokeFunc, 0);

    /// <summary>现在能不能叫：进了游戏、不在副本里（新月岛这类野外图不算副本）、玩家允许其他插件使用。</summary>
    public bool Ready => Look(ready.InvokeFunc, false);

    /// <summary>是不是正在赶路，不管谁叫的。</summary>
    public bool Travelling => Look(travelling.InvokeFunc, false);

    /// <summary>这一趟是哪个插件叫的；玩家自己点的，或者没在赶路，是空的。</summary>
    public string Asker => Look(asker.InvokeFunc, "");

    /// <summary>正在做什么，或者上一趟怎么结束的。给人看的，不要拿来判断。</summary>
    public string Status => Look(status.InvokeFunc, "");

    /// <summary>这一趟分哪几步。</summary>
    public string[] Steps => Look(steps.InvokeFunc, []);

    /// <summary>正在做第几步，从 0 数起；没在赶路是 -1。</summary>
    public int Step => Look(step.InvokeFunc, -1);

    /// <summary>大约还要几秒；还不知道、或者没在赶路是 -1。</summary>
    public float Seconds => Look(seconds.InvokeFunc, -1f);

    /// <summary>去玩家在地图上插的旗。</summary>
    /// <returns>走不了的原因；出发了为 null。下面几个都一样。</returns>
    public string? GoToFlag() => Start(goToFlag.InvokeFunc);

    /// <summary>去这个位置，用世界坐标。</summary>
    public string? GoTo(uint territory, Vector3 position) => Start(() => goTo.InvokeFunc(territory, position));

    /// <summary>只知道平面位置时用：X 是世界坐标的 X，Y 是世界坐标的 Z。</summary>
    public string? GoToPoint(uint territory, Vector2 position) => Start(() => goToPoint.InvokeFunc(territory, position));

    /// <param name="plot">几号地；0 就只到那一区。</param>
    /// <param name="world">先换到哪个服务器；0 就是不换。</param>
    public string? GoToPlot(uint territory, int ward, int plot, uint world = 0) => Start(() => goToPlot.InvokeFunc(territory, ward, plot, world));

    /// <summary>只换服务器。</summary>
    public string? GoToWorld(uint world) => Start(() => goToWorld.InvokeFunc(world));

    /// <summary>停下。只停得了自己叫的那一趟。</summary>
    public string? Stop() => Ask(stop.InvokeFunc);

    private string? Start(Func<string> call)
    {
        var why = Ask(call);

        // 返回以后才算是自己的：改去别处时，前一趟的 Finished 在返回之前就来了。
        if (why is null) mine = true;

        return why;
    }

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
        // 玩家自己点的，或者别的插件叫的，不归这里管。
        if (!mine) return;

        mine = false;
        Finished?.Invoke(arrived, how);
    }

    public void Dispose() => finished.Unsubscribe(OnFinished);
}
