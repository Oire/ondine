namespace Oire.Ondine.Tests.Services;

/// <summary>
/// An <see cref="IProgress{T}"/> that reports on the thread that reports, so nothing is posted to a synchronization
/// context.
/// </summary>
internal sealed class SynchronousProgress(Action<double> report): IProgress<double> {
    public void Report(double value) => report(value);
}
