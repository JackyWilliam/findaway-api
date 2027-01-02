# 探路者（findaway）接口文档

探路者（findaway）是最终幻想 14 的卫月插件，能自己把角色带到某个地方：走、骑、飞、潜水、换图、传送、进住宅区、换服务器都会。

这里写的是**别的插件怎么叫它**。你只要说去哪，怎么去由它决定。

- 接口版本：`1`，探路者 0.2.0.0 起可用
- 懒得看完：把 [PathfinderClient.cs](PathfinderClient.cs) 放进你的项目，直接用
- 要在副本里用：另外一套，探路者 0.5.6.0 起可用，见[副本里](#副本里)，封装是 [PathfinderDuty.cs](PathfinderDuty.cs)

## 让玩家装上探路者

在卫月的自定义插件库里加上这个地址，然后在 `/xlplugins` 里搜索“探路者”：

```text
https://raw.githubusercontent.com/JackyWilliam/DalamudActCompatRepo/main/pluginmaster.json
```

## 2026-12-31：内部名换了

`Pathfinder` 和 `Wayfinder` 都有别人的插件在用，所以探路者从 0.4.0.1 起换成了 `TanLuZhe`，以后就用这个：

| | 0.3.2.0 | 0.4.0.0 | 0.4.0.1 起 |
|---|---|---|---|
| 内部名（`InternalName`） | `Pathfinder` | `Wayfinder` | `TanLuZhe` |
| 聊天命令 | `/pathfinder` | `/wayfinder` | `/findaway` |
| 接口的名字 | `Pathfinder.` 开头 | 没有变 | **没有变**，还是 `Pathfinder.` 开头 |

已经写好的调用不用改。只有一种情况要改：你的代码里拿内部名判断玩家装没装探路者，见下面“怎么判断玩家装没装”。

## 先看个例子

用的是卫月的插件互通（IPC）。不用引用探路者的程序，参数和结果都是普通类型。

```csharp
using System.Numerics;
using Dalamud.Plugin;

public static class Example
{
    public static string Go(IDalamudPluginInterface pluginInterface)
    {
        var goTo = pluginInterface.GetIpcSubscriber<uint, Vector3, string>("Pathfinder.GoTo");

        // 去红玉海（区域 613）的这个位置。返回空字符串就是出发了，不然是走不了的原因。
        return goTo.InvokeFunc(613, new Vector3(350, -119, -231));
    }
}
```

所有名字前面都有 `Pathfinder.`，下面的表里省略了。这是代码里用的名字，探路者以前叫 Pathfinder，为了不让已经接好的插件失效，一直没有换。

## 用之前要知道的

- **在游戏主线程里调用。** `Framework.Update`、界面绘制、命令里都可以；自己开的线程里不行，要用 `framework.RunOnFrameworkThread` 转过去。
- **玩家没装探路者时，调用会抛 `IpcNotReadyError`**，要接住。[PathfinderClient.cs](PathfinderClient.cs) 已经接好了。
- **返回空只代表出发了，不代表到得了。** 算路在后台做，到没到要等 `Finished`。
- 下面“叫它走”的那几个，在副本里不走，副本里要用[另外一套](#副本里)。优雷卡、博兹雅、新月岛、云冠群岛、宇宙探索、无名岛这类野外图不算副本（0.4.2.0 起），但只能去同一张图里的地方，不会把玩家传送出去。
- 玩家可以在探路者的设置里关掉「允许其他插件使用探路者」，关掉后都会被拒绝。
- 玩家设了传送费上限的话，你叫的这一趟也照样受限。
- 它会按方向键。别和 vnavmesh 这类也会走路的功能同时用，两边会抢。会自己走位的 BossMod 不用管：带路时 `vnav.PathIsRunning` 是真的，它看到会先让开（0.5.8.0 起，以前只在代替 vnavmesh 时才这样）。
- 玩家半路上打起来了，它会停下来让出走位，打完再接着走；离目的地三十米以内就算到了，`Finished` 收到 `true`。玩家还能在设置里填“离终点几米就算到”（0.5.8.0 起）。

## 怎么判断玩家装没装

**能不能用，看接口就行，不要看内部名**：调用 `Pathfinder.Version`，拿得到就是装了而且开着，抛 `IpcNotReadyError` 就是用不了。用 [PathfinderClient.cs](PathfinderClient.cs) 的话，`Version` 大于 0 就是能用。

想再分清是“没装”还是“装了没开”，才需要看内部名：

```csharp
using System.Linq;
using Dalamud.Plugin;

public static class PathfinderPresence
{
    /// <summary>装了探路者，不管开没开。</summary>
    public static bool Installed(IDalamudPluginInterface pluginInterface)
    {
        return pluginInterface.InstalledPlugins.Any(plugin => plugin.InternalName == "TanLuZhe");
    }
}
```

不要再认 `Pathfinder` 和 `Wayfinder`：玩家装的可能是别人那个同名的插件。

## 叫它走

结果都是 `string`：空的是出发了，不然是走不了的原因。

| 名字 | 参数 | 做什么 |
|---|---|---|
| `GoToFlag` | 无 | 去玩家在地图上插的旗 |
| `GoTo` | `uint` 区域，`Vector3` 位置 | 去这个位置。有高度，桥上桥下分得清 |
| `GoToPoint` | `uint` 区域，`Vector2` 平面位置 | 只知道平面位置时用，`X` 是世界坐标的 X，`Y` 是世界坐标的 Z。上下有好几层时，去最好走的那层 |
| `GoToPlot` | `uint` 住宅区，`int` 第几区，`int` 几号，`uint` 服务器 | 去住宅区。区是 1 到 30，号是 1 到 60，号填 0 就只到那一区；服务器填 0 就是不换 |
| `GoToWorld` | `uint` 服务器 | 只换服务器。能去哪些以游戏实际开放的为准：国服大区已经互通，都能去；国际服只能去现在这个大区里的 |
| `Stop` | 无 | 停下。只停得了你自己叫的那一趟 |

正在走的时候可以再叫一次，它会改去新的地方。

换服务器看的是游戏 `World` 表里的 `DataCenter` 编号，编号一样就能去。国服 7.59 大区互通以后，29 个服务器的编号都是 101，陆行鸟、莫古力、猫小胖、豆豆柴只是选服务器时的分组，互相都能去。

## 问它

| 名字 | 结果 | 意思 |
|---|---|---|
| `Version` | `int` | 接口版本，现在是 1 |
| `Ready` | `bool` | 现在能不能叫：进了游戏、不在副本里（新月岛这类野外图不算副本）、玩家允许其他插件使用。不包括“有没有别人正在用” |
| `Travelling` | `bool` | 是不是正在赶路，不管谁叫的 |
| `Asker` | `string` | 这一趟是哪个插件叫的；玩家自己点的，或者没在赶路，是空的 |
| `Status` | `string` | 正在做什么，或者上一趟怎么结束的。给人看的中文 |
| `Steps` | `string[]` | 这一趟分哪几步，例如“飞 345 米”。还在算路、或者没在赶路时是空的 |
| `Step` | `int` | 正在做第几步，从 0 数起；没在赶路是 -1。全部做完的那一刻会等于 `Steps` 的长度 |
| `Seconds` | `float` | 大约还要几秒；还不知道、或者没在赶路是 -1 |

## 它会告诉你

| 名字 | 参数 | 什么时候 |
|---|---|---|
| `Finished` | `bool` 到没到，`string` 怎么结束的 | 每一趟结束时，包括玩家自己点的，和中途改去别处的 |

要注意三点：

- **怎么认出是自己那一趟**：叫它走、返回空以后，下一次 `Finished` 就是你的。别的插件和你抢不了，见下面“谁说了算”。
- 你在路上又叫了一次时，前一趟会先结束，`Finished(false, "改去别处了")` 在你那次调用**返回之前**就会来。
- 收到 `Finished` 想接着去下一处，**等下一帧再叫**，不要在回调里直接叫。

探路者自己被关掉时不会发 `Finished`，再调用会抛 `IpcNotReadyError`。

## 副本里

探路者 0.5.6.0 起，哪个插件都能叫它在副本里走到一点。**能不能走看玩家自己**，两样都要有：

1. 登录着 RAccount，也就是 DACT 的账号。DACT 登录着就行；没有的在探路者的设置里登录或者注册。
2. 在探路者的设置里同意“我已知悉副本内使用有风险，若导致封号后果自负”。

少一样，`WalkTo` 就返回原因，里面写着去哪里开，**原样给玩家看就好**。请不要替玩家去点同意。

| 名字 | 参数 | 结果 | 做什么 |
|---|---|---|---|
| `Duty.WalkTo` | `Vector3` 位置 | `string` | 走到这一点。空的是出发了，不然是走不了的原因 |
| `Duty.Stop` | 无 | `string` | 停下。只停得了你自己叫的那一趟 |
| `Duty.Walking` | 无 | `bool` | 正在走，或者正在算路，不管谁叫的 |
| `Duty.Status` | 无 | `string` | 在做什么，或者怎么结束的。给人看的，不要拿来判断 |
| `Duty.Finished` | `bool` 到没到，`string` 怎么结束的 | | 插件叫的一趟结束时会通知 |

全名前面一样有 `Pathfinder.`，例如 `Pathfinder.Duty.WalkTo`。

```csharp
using System;
using System.Numerics;
using Dalamud.Plugin;

public sealed class DutyExample : IDisposable
{
    private readonly PathfinderDuty pathfinder;

    public DutyExample(IDalamudPluginInterface pluginInterface)
    {
        pathfinder = new PathfinderDuty(pluginInterface);
        pathfinder.Finished += OnFinished;
    }

    public void Go(Vector3 position)
    {
        if (pathfinder.WalkTo(position) is { } why)
        {
            // 没出发，why 是原因，写给玩家看
        }
    }

    private void OnFinished(bool arrived, string how)
    {
        // arrived 为假时，how 写着为什么。多半是门没开，过一会儿再叫
    }

    public void Dispose()
    {
        pathfinder.Finished -= OnFinished;
        pathfinder.Dispose();
    }
}
```

它管什么，不管什么：

- 只走路，只在当前这张图里走。不骑、不飞、不传送。
- 会绕开墙、跳小坎；走得过去就不往下跳，没有别的路才跳。
- **不躲技能，不看机制，不打怪。** 什么时候走、走到哪，由你的插件决定。
- **不知道门开没开。** 走到关着的门前会停下，说走不过去；等门开了你再叫一次。
- 被推走、被定住时会松手，等能动了再接着走。
- 和别的玩家对战的地方（纷争前线、水晶冲突这些）不带路，登录、同意了也一样。

要注意：

- **`Duty.WalkTo` 返回空，只代表出发了。** 叫了以后人没动，先看 `Duty.Status`，再看 `Duty.Finished` 里的原因。
- 第一次在一个副本里叫，要先读地图，会多等一两秒，这时 `Duty.Walking` 已经是真的。
- 优雷卡、新月岛这类野外图里，两套都能用，也都不用登录。玩家自己点了去别处，你这一趟会停下，`Duty.Finished` 收到 `false`。
- 玩家自己在副本里点了去旗子那里的时候，你叫会回“玩家自己正在用”。
- 玩家装的是 0.5.5.0 或更早的版本时叫不动，会返回一句原因，请他更新探路者。

## 谁说了算

- 玩家自己点的那一趟，插件改不了，也停不了。
- 一个插件叫的那一趟，别的插件改不了，也停不了。
- 玩家随时可以停下，或者自己改去别处。自己动手走满 5 秒也会停，`Finished` 收到 `false`（0.5.8.0 起，玩家可以关掉）。玩家自己停下的命令是 `/findaway stop`，要写进你的帮助里的话请写这个。

被拒绝时返回的是“玩家自己正在用”或者“某某插件 正在用”。

## 常见的原因

这些字是给人看的，以后可能会改，**不要拿它来判断**。要判断就看是不是空的，或者 `Finished` 的第一个参数。

| 返回的字 | 意思 |
|---|---|
| 玩家在探路者的设置里没有允许其他插件使用 | 设置里关掉了 |
| 要在游戏主线程里调用 | 在别的线程里叫了 |
| 在副本里，出来再走 | 副本里要用 `Duty.WalkTo`，见[副本里](#副本里) |
| 副本里带路要先登录…… | 玩家没登录，在探路者的设置里登录 |
| 副本里带路要先勾选…… | 玩家还没同意风险说明，在探路者的设置里 |
| 正在确认登录，稍等一下再试 | 刚打开游戏，正在跟账号服务器确认，过几秒再叫 |
| 对战里不带路 | |
| 不在副本里，外面请用公开的接口 | 在外面叫了 `Duty.WalkTo`，外面用 `GoTo` |
| 在这张图里只能去图里的地方，要去别处先退出来 | 人在新月岛这类图里，却叫它去别的图或者换服务器 |
| 手上有事（制作、采集、交易或搬东西），做完再走 | |
| 地图上没有插旗…… | 叫了 `GoToFlag`，但没有旗 |
| 旗子在住宅区，先选去第几区 | 改用 `GoToPlot` |
| 没有这一区或这个号 | `GoToPlot` 的参数不对 |
| 去不了这个服务器 | 没有这个编号，或者游戏不让从现在的服务器过去，例如国际服的其他大区 |
| 在队伍里换不了服务器，先退队 | |
| 出错了 | 探路者自己出错，详细的在卫月日志里 |

## 编号从哪来

- **区域**：游戏表 `TerritoryType` 的行号，和 `IClientState.TerritoryType` 一样。
- **位置**：世界坐标，和 `IGameObject.Position` 一样，不是地图上写的 X、Y。
- **服务器**：游戏表 `World` 的行号。
- **住宅区**：

| 编号 | 住宅区 |
|---|---|
| 339 | 海雾村 |
| 340 | 薰衣草苗圃 |
| 341 | 高脚孤丘 |
| 641 | 白银乡 |
| 979 | 穹顶皓天 |

## 用现成的封装

[PathfinderClient.cs](PathfinderClient.cs) 把上面的接口都包好了：没装探路者时返回原因，不会抛异常；`Finished` 只在你自己叫的那一趟结束时才来。

```csharp
using System;
using Dalamud.Plugin;

public sealed class ClientExample : IDisposable
{
    private readonly PathfinderClient pathfinder;

    public ClientExample(IDalamudPluginInterface pluginInterface)
    {
        pathfinder = new PathfinderClient(pluginInterface);
        pathfinder.Finished += OnFinished;
    }

    public void GoHome()
    {
        // 白银乡 12 区 32 号，不换服务器
        if (pathfinder.GoToPlot(641, 12, 32) is { } why)
        {
            // 没走成，why 是原因，可以写给玩家看
        }
    }

    private void OnFinished(bool arrived, string how)
    {
        // arrived 是到没到
    }

    public void Dispose()
    {
        pathfinder.Finished -= OnFinished;
        pathfinder.Dispose();
    }
}
```

## 版本约定

- 只是多加接口，`Version` 不变。
- 改了已有接口的名字、参数或结果，`Version` 加一，并写在这里。

## 现在的状况

- 国服可用，DACT 的狩猎情报已经用这套接口带路。
- 副本里的那一套是 0.5.6.0 新开放的，还没有在游戏里完整测过。
- 国际服只核对过程序能对上，没有在游戏里跑过。
- 遇到不对的地方，请在这个库提 issue。

## 许可

这个库里的文档和代码用 [MIT 许可证](LICENSE)，可以直接放进你的插件。探路者插件本身不在这个许可范围内。
