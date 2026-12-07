namespace DTechCaptureStudio.Core.Abstractions;

/// <summary>Wall-clock time source, injectable so that time-dependent logic can be tested.</summary>
public interface ISystemClock
{
    /// <summary>Current local time.</summary>
    DateTimeOffset Now { get; }
}

/// <summary>Default clock backed by <see cref="DateTimeOffset.Now"/>.</summary>
public sealed class SystemClock : ISystemClock
{
    /// <inheritdoc />
    public DateTimeOffset Now => DateTimeOffset.Now;
}
