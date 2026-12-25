using System.Runtime.InteropServices;
using Center;
using Common.Context;
using Game;
using Insight;
using Portal;

// 严格按 --key=value 格式解析：--kind=<portal|game|center|insight> --id=<N> [--serverType=<normal|cross>]
string? nodeKindArgument = null;
var nodeIdArgument = 1;
string? serverTypeArgument = null;

foreach (var currentArgument in args)
{
    var equalIndex = currentArgument.IndexOf('=');
    if (!currentArgument.StartsWith("--", StringComparison.Ordinal) || equalIndex <= 2)
    {
        Console.Error.WriteLine($"非法启动参数: {currentArgument}，所有参数必须使用 --key=value 格式");
        Environment.ExitCode = 1;
        return;
    }

    var argumentKey = currentArgument[..equalIndex].ToLowerInvariant();
    var argumentValue = currentArgument[(equalIndex + 1)..];
    switch (argumentKey)
    {
        case "--kind":
            nodeKindArgument = argumentValue;
            break;
        case "--id":
            if (!int.TryParse(argumentValue, out nodeIdArgument) || nodeIdArgument < 1)
            {
                Console.Error.WriteLine($"非法的节点编号 --id={argumentValue}，必须为正整数");
                Environment.ExitCode = 1;
                return;
            }
            break;
        case "--servertype":
            serverTypeArgument = argumentValue;
            break;
        default:
            Console.Error.WriteLine($"未知启动参数: {currentArgument}");
            Environment.ExitCode = 1;
            return;
    }
}

if (string.IsNullOrWhiteSpace(nodeKindArgument) || !NodeKindExtensions.TryParseNodeKind(nodeKindArgument, out var nodeKind))
{
    Console.Error.WriteLine("用法: dotnet Server.dll --kind=<portal|game|center|insight> --id=<N> [--serverType=<normal|cross>]");
    Environment.ExitCode = 1;
    return;
}

var gameServerType = GameServerType.Normal;
if (!string.IsNullOrWhiteSpace(serverTypeArgument))
{
    if (nodeKind != NodeKind.Game)
    {
        Console.Error.WriteLine($"非 Game 节点不允许传入 --serverType={serverTypeArgument}");
        Environment.ExitCode = 1;
        return;
    }
    if (!GameServerTypeExtensions.TryParseServerType(serverTypeArgument, out gameServerType))
    {
        Console.Error.WriteLine($"非法的 --serverType={serverTypeArgument}，仅支持 normal 或 cross");
        Environment.ExitCode = 1;
        return;
    }
}

using var shutdownCancellationTokenSource = new CancellationTokenSource();
void TriggerShutdown()
{
    if (!shutdownCancellationTokenSource.IsCancellationRequested)
    {
        shutdownCancellationTokenSource.Cancel();
    }
}

Console.CancelKeyPress += (_, cancelEventArgs) =>
{
    cancelEventArgs.Cancel = true;
    TriggerShutdown();
};

using var sigTermRegistration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signalContext =>
{
    signalContext.Cancel = true;
    TriggerShutdown();
});
using var sigIntRegistration = PosixSignalRegistration.Create(PosixSignal.SIGINT, signalContext =>
{
    signalContext.Cancel = true;
    TriggerShutdown();
});

var nodeId = new NodeId(nodeIdArgument);

await (nodeKind switch
{
    NodeKind.Portal => PortalStart.RunAsync(nodeId, shutdownCancellationTokenSource.Token),
    NodeKind.Game => GameStart.RunAsync(nodeId, gameServerType, shutdownCancellationTokenSource.Token),
    NodeKind.Center => CenterStart.RunAsync(nodeId, shutdownCancellationTokenSource.Token),
    NodeKind.Insight => InsightStart.RunAsync(nodeId, shutdownCancellationTokenSource.Token),
    _ => throw new ArgumentOutOfRangeException()
});
