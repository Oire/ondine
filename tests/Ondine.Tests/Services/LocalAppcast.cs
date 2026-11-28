using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Chaos.NaCl;
using NetSparkleUpdater.Downloaders;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// An appcast, its signature and a fake installer in a temporary folder, signed with an Ed25519 key pair made for
/// the test, and an <see cref="UpdateService"/> that reads them as local files: no test reaches the real update
/// host, and no key is committed.
/// </summary>
internal sealed class LocalAppcast: IDisposable {
    /// <summary>The version the services this makes say they are.</summary>
    public const string InstalledVersion = "1.0.0.33";

    private readonly byte[] _seed = RandomNumberGenerator.GetBytes(32);

    public LocalAppcast() {
        Folder = Path.Combine(Path.GetTempPath(), "Ondine.Tests", "updates-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        PublicKey = Convert.ToBase64String(Ed25519.PublicKeyFromSeed(_seed));
    }

    public string Folder { get; }

    /// <summary>Where the services this makes download installers to.</summary>
    public string DownloadFolder => Path.Combine(Folder, "downloads");

    public string AppcastPath => Path.Combine(Folder, "appcast.xml");

    public string AppcastUrl => new Uri(AppcastPath).AbsoluteUri;

    /// <summary>The public half of the test's key pair, base64.</summary>
    public string PublicKey { get; }

    /// <summary>The fake installer: bytes that aren't a program, so nothing could run it.</summary>
    public byte[] Installer { get; } = Encoding.ASCII.GetBytes(
        "Not a program: the fake installer of Ondine's update tests. " + new string('x', 64 * 1024));

    public string InstallerPath => Path.Combine(Folder, "ondine-v1.1.0.4-setup.exe");

    /// <summary>The Ed25519 signature of <paramref name="data"/> with the test's key, base64.</summary>
    public string Sign(byte[] data) {
        var signer = new Ed25519Signer();
        signer.InitWithNonExpandedPrivateKey(Ed25519.PublicKeyFromSeed(_seed), _seed);
        signer.AddToBuffer(data, 0, data.Length);
        return Convert.ToBase64String(signer.GenerateSignature());
    }

    /// <summary>
    /// Writes the fake installer and an appcast offering it as <paramref name="version"/>, with its signature.
    /// </summary>
    /// <param name="version">The version offered.</param>
    /// <param name="notes">The release notes, Markdown as the release script embeds them; null for none.</param>
    /// <param name="badInstallerSignature">Signs other bytes than the installer's.</param>
    /// <param name="badAppcastSignature">Signs other bytes than the appcast's.</param>
    public void Publish(string version, string? notes = null, bool badInstallerSignature = false,
        bool badAppcastSignature = false) {
        File.WriteAllBytes(InstallerPath, Installer);
        XNamespace sparkle = "http://www.andymatuschak.org/xml-namespaces/sparkle";
        var item = new XElement("item",
            new XElement("title", "Ondine " + version),
            new XElement("pubDate", "Sat, 28 Nov 2026 10:00:00 +00:00"),
            new XElement("enclosure",
                new XAttribute("url", new Uri(InstallerPath).AbsoluteUri),
                new XAttribute(sparkle + "version", version),
                new XAttribute("length", Installer.Length),
                new XAttribute(sparkle + "os", "windows"),
                new XAttribute("type", "application/octet-stream"),
                new XAttribute(sparkle + "signature",
                    Sign(badInstallerSignature ? Encoding.ASCII.GetBytes("another file") : Installer))));
        if (notes is not null) {
            item.AddFirst(new XElement("description", notes));
        }

        var appcast = new XDocument(new XElement("rss",
            new XAttribute("version", "2.0"),
            new XAttribute(XNamespace.Xmlns + "sparkle", sparkle),
            new XElement("channel", new XElement("title", "Ondine"), item))).ToString();
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(appcast);
        File.WriteAllBytes(AppcastPath, bytes);
        File.WriteAllText(AppcastPath + ".signature",
            Sign(badAppcastSignature ? Encoding.ASCII.GetBytes("another appcast") : bytes));
    }

    /// <summary>A service reading this appcast as local files, verified with <paramref name="publicKey"/>.</summary>
    public UpdateService CreateService(IUpdateReporter reporter, string? publicKey = null) =>
        new(reporter, InstalledVersion, AppcastUrl, publicKey ?? PublicKey, DownloadFolder,
            new LocalFileAppCastDownloader { UseLocalUriPath = true },
            new LocalFileDownloader(new SparkleLogWriter()) { UseLocalUriPath = true });

    /// <summary>The installers downloaded so far.</summary>
    public IReadOnlyList<string> Downloads() => Directory.Exists(DownloadFolder)
        ? Directory.GetFiles(DownloadFolder, UpdateService.DownloadNamePrefix + "*")
        : [];

    public void Dispose() {
        try {
            Directory.Delete(Folder, recursive: true);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // A file still open; the temporary folder is cleaned up some other time.
        }
    }
}
