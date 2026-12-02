using System.Diagnostics;
using System.Text;

static class Workflow
{
    const string SizeKey = "IDEVICERESTORE_CRYPTEX_SIZE_MIB";

    public static ProcessStartInfo Update(string root, string ecid, string ipsw, string? size)
    {
        var info = Native(root, Path.Combine("patched", "bin", "idevicerestore.exe"), "-y", "-P", "-i", ecid, ipsw);
        info.Environment.Remove(SizeKey);
        if (size is not null) info.Environment[SizeKey] = size;
        return info;
    }

    public static ProcessStartInfo Query(string root) => Native(root, Path.Combine("prefix", "bin", "irecovery.exe"), "-q");

    public static ProcessStartInfo Suggest(string root, string python, string ipsw, string log)
    {
        var info = Command(root, python, "-u", Path.Combine(root, "tools", "suggest_cryptex_size.py"), ipsw);
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
        if (log.Length != 0) { info.ArgumentList.Add("--log"); info.ArgumentList.Add(log); }
        return info;
    }

    static ProcessStartInfo Native(string root, string file, params string[] args)
    {
        var engine = Path.Combine(root, "engine");
        if (Directory.Exists(engine))
        {
            var portable = Command(root, Path.Combine(engine, Path.GetFileName(file)), args);
            portable.Environment["PATH"] = string.Join(Path.PathSeparator, engine, Environment.SystemDirectory);
            return portable;
        }
        var build = Path.Combine(root, "local-build");
        var info = Command(build, Path.Combine(build, file), args);
        info.Environment["PATH"] = string.Join(Path.PathSeparator,
            new[] { Path.Combine(build, "prefix", "bin"), Path.Combine(build, "msys64", "mingw64", "bin"), info.Environment["PATH"] });
        return info;
    }

    static ProcessStartInfo Command(string folder, string file, params string[] args)
    {
        var info = new ProcessStartInfo(file) { WorkingDirectory = folder, UseShellExecute = false,
            CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return info;
    }
}
