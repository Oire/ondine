using System.Globalization;
using Serilog;

namespace Oire.Ondine.Services;

/// <summary>
/// Routes NetSparkle's log output through Serilog, into Ondine's log, as PlanCake does. NetSparkle's message is a
/// .NET format string, not a Serilog template: it's formatted here and logged under one constant template. NetSparkle
/// gives no level; <see cref="UpdateService"/> logs a failed check at Warning, so it reaches the errors logs.
/// </summary>
internal sealed class SparkleLogWriter: NetSparkleUpdater.Interfaces.ILogger {
    private static readonly ILogger Logger = Log.ForContext<UpdateService>();

    public void PrintMessage(string message, params object[]? arguments) =>
        Logger.Information("NetSparkle: {Message}", Format(message, arguments));

    /// <summary>
    /// NetSparkle's message with its arguments filled in. A message that doesn't format (its braces are text, say) is
    /// returned as it is, with the arguments after it, so none is lost from the log.
    /// </summary>
    internal static string Format(string? message, object?[]? arguments) {
        message ??= String.Empty;
        if (arguments is not { Length: > 0 }) {
            return message;
        }

        try {
            return String.Format(CultureInfo.InvariantCulture, message, arguments);
        } catch (FormatException) {
            return message + " " + String.Join(", ", arguments);
        }
    }
}
