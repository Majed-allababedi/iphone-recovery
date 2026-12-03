using System.IO.Compression;
using System.Security.Cryptography;

static class EmbeddedPortable
{
    public static string? Extract()
    {
        using var payload = typeof(EmbeddedPortable).Assembly.GetManifestResourceStream("iPhoneRecovery.PortablePayload.zip");
        if (payload is null) return null;

        var id = Convert.ToHexString(SHA256.HashData(payload));
        payload.Position = 0;
        var parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iPhoneRecovery", "Runtime");
        var root = Path.Combine(parent, id);
        if (Directory.Exists(root)) return root;

        Directory.CreateDirectory(parent);
        var staging = Path.Combine(parent, $"{id}.{Guid.NewGuid():N}.partial");
        Directory.CreateDirectory(staging);
        try
        {
            using (var zip = new ZipArchive(payload, ZipArchiveMode.Read, leaveOpen: true))
                zip.ExtractToDirectory(staging);
            // Expose only a complete extraction, even if two copies start together.
            try { Directory.Move(staging, root); }
            catch (IOException) when (Directory.Exists(root)) { }
            return root;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }
}
