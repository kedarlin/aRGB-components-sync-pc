namespace ArgbSync.Core;

/// <summary>An error whose message is written for the user and can be shown as is.</summary>
public class UserFacingException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The OpenRGB connection broke mid-call. Worth one immediate reconnect, unlike a setup problem.</summary>
public sealed class ConnectionLostException(Exception inner)
    : UserFacingException($"Lost the connection to OpenRGB ({Errors.Describe(inner)})", inner);

public static class Errors
{
    /// <summary>A readable message for any exception: ours as written, others with their type for bug reports.</summary>
    public static string Describe(Exception e) => e switch
    {
        UserFacingException => e.Message,
        _ when string.IsNullOrWhiteSpace(e.Message) => e.GetType().Name,
        _ => $"{e.GetType().Name}: {e.Message}",
    };
}
