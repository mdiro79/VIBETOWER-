using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace VibeTower;

internal static class MediaSetup
{
    internal const string Download = "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip";
    private const string ExpectedSha256 = "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd";

    public static async Task Install()
    {
        var app = AppContext.BaseDirectory;
        var work = Directory.CreateTempSubdirectory("vibetower-media-");
        string zip = Path.Combine(work.FullName, "media.zip");
        string pending = Path.Combine(app, $"ffmpeg-{Guid.NewGuid():N}.pending");
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(8) };
            using var response = await client.GetAsync(Download, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
            await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
            await using (var file = new FileStream(zip, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                await input.CopyToAsync(file, timeout.Token).ConfigureAwait(false);

            using (var verified = File.OpenRead(zip))
            {
                string actual = Convert.ToHexString(await SHA256.HashDataAsync(verified, timeout.Token).ConfigureAwait(false));
                if (!string.Equals(actual, ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The media engine download did not match its expected SHA-256.");
            }
            using var archive = ZipFile.OpenRead(zip);
            var ffmpeg = archive.Entries.SingleOrDefault(entry => entry.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.Ordinal))
                ?? throw new IOException("The media engine download does not contain ffmpeg.exe.");
            ffmpeg.ExtractToFile(pending);
            var terms = archive.Entries.FirstOrDefault(entry => entry.Name is "LICENSE" or "LICENSE.txt");
            terms?.ExtractToFile(Path.Combine(app, "FFmpeg-LICENSE.txt"), overwrite: true);
            File.Move(pending, Path.Combine(app, "ffmpeg.exe"), overwrite: true);
        }
        finally
        {
            File.Delete(pending);
            work.Delete(recursive: true);
        }
    }
}
