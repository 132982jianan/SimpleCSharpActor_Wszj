using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Common.Log;

/// <summary>将 AsyncLocal CallOrigin 注入每条 Serilog 日志的自定义富化器</summary>
public sealed class CallOriginEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("Origin", CallOrigin.Current));
    }
}

/// <summary>Serilog 控制台 + 滚动文件日志初始化器（输出至 ../logs/&lt;processName&gt;.log）</summary>
public static class LogInit
{
    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] [{Origin}] {Message:lj}{NewLine}{Exception}";

    public static void Init(string processName)
    {
        var logDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "logs"));
        try
        {
            Directory.CreateDirectory(logDirectory);
        }
        catch
        {
            logDirectory = Path.Combine(Path.GetTempPath(), "simple-csharp-actor-logs");
            Directory.CreateDirectory(logDirectory);
        }

        var logFilePath = Path.Combine(logDirectory, $"{processName}-.log");
        Serilog.Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .MinimumLevel.Override("Grpc", LogEventLevel.Warning)
            .MinimumLevel.Override("Nacos", LogEventLevel.Warning)
            .Enrich.With(new CallOriginEnricher())
            .WriteTo.Console(outputTemplate: OutputTemplate)
            .WriteTo.File(
                logFilePath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                outputTemplate: OutputTemplate)
            .CreateLogger();
    }
}
