using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary>An <see cref="IUpdateReporter"/> that counts what it was asked to tell the user.</summary>
internal sealed class FakeUpdateReporter: IUpdateReporter {
    public int UpToDate { get; private set; }

    public int Failed { get; private set; }

    public void ReportUpToDate() => UpToDate++;

    public void ReportCheckFailed() => Failed++;
}
