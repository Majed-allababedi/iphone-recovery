# Storage Recovery — Windows x64 Portable

Extract the entire ZIP to a writable folder and open `StorageRecovery.exe`. Keep the `engine`, `python`, and `tools` folders alongside it. Python and the .NET desktop runtime are included; no WSL or separate install of those runtimes is needed. The appropriate Apple Mobile Device USB driver/service is a separate system prerequisite; this package does not install or replace it.

The app is a graphical wrapper for the [original 3SENN workflow](https://github.com/3SENN/iphone-stuck-in-recovery-full-storage). It uses the original sizing helper and the original patched `idevicerestore` without extra recovery logic. Use the `Query Recovery` button to read device information. Select the Apple-signed IPSW for the exact device and optionally the log from a previous failed update with that same IPSW. To calculate the override, use `Suggest Size`. Logs produced by the native update tool are written next to the application. Both update buttons write to the phone; neither is a read-only test.

If you do not already have a suitable log, start with `Update without override`. After the attempt, the app selects that attempt's log in `Restore log` if the engine created it and the selected device, IPSW, and log field are unchanged. If the log shows the targeted `install_splat` space failure, the app suggests clicking `Suggest Size`. It never starts a second update automatically. If the first update completed successfully, do not run it again with the override.

This method targets a prior update that failed with `install_splat` and `Failed preallocation due to space`. It is not a general Recovery-mode fix. The phone's low-space cleanup may remove data, and data preservation is not guaranteed. Do not use the bundled command-line programs directly unless familiar with their upstream behavior; the native engine retains its original feature set.

Windows x64 only. Local build, not code-signed as a package. No physical phone recovery or preservation of phone data is certified.

The original Windows app is licensed under Waqf General Public License 2.0. Inside the ZIP, `licenses/Waqf-2.0-AR.txt` is the controlling Arabic text and `licenses/Waqf-2.0-EN.txt` is the informal English translation. The original 3SENN helper, patch, engine, and bundled dependencies retain their separate licenses in `licenses/`.
