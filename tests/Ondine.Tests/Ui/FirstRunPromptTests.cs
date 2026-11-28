using AwesomeAssertions;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;
using Oire.Ondine.Ui.SettingsPages;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// <see cref="FirstRunPrompt"/>, built without showing it, and the main window asking it once: Set up VPN protection
/// opens Settings on its VPN protection page, and Not now, Escape included, opens nothing.
/// </summary>
public sealed class FirstRunPromptTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public Task ThePrompt_HasItsOwnLabels_AndACancelStyle_SoEscapeMeansNotNow() => Gui.WithFrame(frame => {
        using var dialog = FirstRunPrompt.Create(frame);

        dialog.HasCustomLabels.Should().BeTrue();
        dialog.OKLabel.Should().Be("&Set up VPN protection");
        dialog.CancelLabel.Should().Be("&Not now");
        dialog.Caption.Should().Be("Ondine");
        dialog.Message.Should().Be(FirstRunPrompt.Message);
        dialog.MessageDialogStyle.Should().HaveFlag(MessageDialogStyle.Ok);
        dialog.MessageDialogStyle.Should().HaveFlag(MessageDialogStyle.Cancel, "Escape returns Cancel");
        dialog.MessageDialogStyle.Should().HaveFlag(MessageDialogStyle.IconQuestion);
    });

    [Fact]
    public void TheMessage_ExplainsTheKillSwitch_InTwoSentences() {
        var sentences = FirstRunPrompt.Message.Split(['.', '?'], StringSplitOptions.RemoveEmptyEntries
            | StringSplitOptions.TrimEntries);

        sentences.Should().HaveCount(2);
        FirstRunPrompt.Message.Should().Contain("VPN");
    }

    [Theory]
    [InlineData(StandardId.Ok, true)]
    [InlineData(StandardId.Cancel, false)]
    [InlineData(StandardId.No, false)]
    [InlineData(StandardId.Close, false)]
    public void OnlyOk_MeansSetUp(int id, bool setUp) => FirstRunPrompt.WantsSetup(id).Should().Be(setUp);

    [Fact]
    public Task SetUp_OpensSettingsOnTheVpnPage_AndTheAnswerIsRecorded() => Gui.Run(async () => {
        var window = _fixture.Create();
        List<string> shown = [];
        SettingsPage? page = null;
        window.ShowModalDialog = dialog => {
            shown.Add(dialog.GetType().Name);
            if (dialog is SettingsDialog settings) {
                page = (SettingsPage)settings.Pages.Selection;
                return StandardId.Cancel;
            }

            return StandardId.Ok;
        };

        try {
            window.OfferVpnProtection();

            shown.Should().Equal(nameof(MessageDialog), nameof(SettingsDialog));
            page.Should().Be(SettingsPage.Vpn);
            _fixture.Settings.ReadBack().Vpn.FirstRunPromptShown.Should().BeTrue();
            _fixture.Settings.ReadBack().Vpn.Enabled.Should().BeFalse("Cancel in Settings left the kill switch off");
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    [Fact]
    public Task NotNow_OpensNothing_AndIsAskedOnlyOnce() => Gui.Run(async () => {
        var window = _fixture.Create();
        var asked = 0;
        window.ShowModalDialog = dialog => {
            asked++;
            dialog.Should().BeOfType<MessageDialog>();
            return StandardId.Cancel;
        };

        try {
            window.OfferVpnProtection();
            window.OfferVpnProtection();

            asked.Should().Be(1, "the answer is recorded, so it isn't asked again");
            _fixture.Settings.ReadBack().Vpn.FirstRunPromptShown.Should().BeTrue();
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    [Fact]
    public Task SettingsThatCouldntBeRead_AreToldOf_AndSetUpOpensTheVpnPage() {
        File.WriteAllText(_fixture.Settings.Service.FilePath, "{ \"vpn\": tr");
        _fixture.Settings.Service.Load();

        return Gui.Run(async () => {
            var window = _fixture.Create();
            List<string> shown = [];
            window.ShowModalDialog = dialog => {
                if (dialog is MessageDialog box) {
                    shown.Add(box.Message);
                    box.MessageDialogStyle.Should().HaveFlag(MessageDialogStyle.IconWarning);
                    return StandardId.Ok;
                }

                var settings = dialog.Should().BeOfType<SettingsDialog>().Subject;
                shown.Add(((SettingsPage)settings.Pages.Selection).ToString());
                return StandardId.Cancel;
            };

            try {
                window.OfferVpnProtection();

                shown.Should().Equal(FirstRunPrompt.UnreadableMessage, nameof(SettingsPage.Vpn));
                _fixture.Settings.Service.Current.Vpn.Enabled.Should().BeTrue("it stays on until the user chooses");
            } finally {
                window.Dispose();
            }

            await Gui.WaitUntil(() => window.IsDestroyed);
        });
    }

    [Fact]
    public Task OnceAnswered_ItIsNotAsked() {
        _fixture.Settings.Service.Update(new AppSettings { Vpn = new VpnSettings { FirstRunPromptShown = true } });

        return Gui.Run(async () => {
            var window = _fixture.Create();
            var asked = 0;
            window.ShowModalDialog = _ => {
                asked++;
                return StandardId.Cancel;
            };

            try {
                window.OfferVpnProtection();
                asked.Should().Be(0);
            } finally {
                window.Dispose();
            }

            await Gui.WaitUntil(() => window.IsDestroyed);
        });
    }
}
