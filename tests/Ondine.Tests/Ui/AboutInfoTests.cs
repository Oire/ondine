using System.Reflection;
using AwesomeAssertions;
using Oire.Ondine.Ui;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests.Ui;

public class AboutInfoTests {
    private static readonly Assembly Ondine = typeof(App).Assembly;

    [Fact]
    public void TheName_IsOndine() {
        AboutInfo.For(Ondine).Name.Should().Be("Ondine");
    }

    [Fact]
    public void TheVersion_IsTheInformationalVersion_WithoutBuildMetadata() {
        var informational = Ondine.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

        var version = AboutInfo.For(Ondine).Version;

        version.Should().NotBeNullOrWhiteSpace();
        informational.Should().StartWith(version);
        version.Should().NotContain("+");
    }

    [Fact]
    public void TheVersion_DropsTheBuildMetadata() {
        // The runtime's informational version carries its commit after a "+".
        var runtime = typeof(object).Assembly;

        AboutInfo.VersionOf(runtime).Should().NotBeNullOrWhiteSpace().And.NotContain("+");
    }

    [Fact]
    public void TheVersion_FallsBackToTheAssemblyVersion() {
        var name = new AssemblyName("Ondine.Tests.NoInformationalVersion") { Version = new Version(1, 2, 3, 4) };
        var assembly = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(
            name,
            System.Reflection.Emit.AssemblyBuilderAccess.Run
        );

        AboutInfo.VersionOf(assembly).Should().Be("1.2.3.4");
    }

    [Fact]
    public void TheCopyright_IsOireSoftware() {
        AboutInfo.For(Ondine).Copyright.Should().Be("Copyright © Oire Software");
    }

    [Fact]
    public void TheLicense_IsApache2() {
        AboutInfo.For(Ondine).License.Should().Contain("Apache License, Version 2.0");
    }

    [Fact]
    public void TheResponsibilityLine_SaysTheUserAnswersForWhatTheyDownloadAndShare() {
        AboutInfo.For(Ondine).Responsibility.Should()
            .Be("You are responsible for what you download and share with Ondine.");
    }

    [Fact]
    public void TheWebsite_IsOndinesOwn() {
        AboutInfo.For(Ondine).WebSite.Should().Be("https://ondine.oire.dev");
    }
}
