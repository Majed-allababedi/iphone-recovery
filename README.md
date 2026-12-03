# iPhone Recovery

A portable Windows x64 app for iPhones stuck in Recovery mode after an iOS update failed because storage was nearly full. If the update reported [Error 1110](#iphone-update-error-1110), check the restore log to see whether this tool can help.

> **Data preservation is not guaranteed.** The update writes to the phone, and iOS may delete data during low-space cleanup. The app does not bypass a passcode, Activation Lock, or Apple firmware signing.

## iPhone update Error 1110

iPhone Recovery targets failed updates where the restore log shows `install_splat` and `Failed preallocation due to space`. If your update reported Error 1110 and the log shows that failure, this tool can attempt an update without requesting an erase. The same patch was [reported to recover an iPhone 12 mini on Windows](https://github.com/3SENN/iphone-stuck-in-recovery-full-storage/issues/40) after that log failure; the report used a separate MSYS2 build, not this portable app.

Error 1110 alone is not enough to tell whether the tool applies. It does not fix failures that stop earlier at [`space_checks`](https://github.com/3SENN/iphone-stuck-in-recovery-full-storage/issues/38) or repair [APFS damage that prevents `split_data_volume`](https://github.com/3SENN/iphone-stuck-in-recovery-full-storage/issues/24).

## Download

[Download v0.2.0 for Windows x64](https://github.com/Majed-allababedi/iphone-recovery/releases/download/v0.2.0/StorageRecovery-Windows-x64-Portable-AutoLog.zip) · [SHA-256 checksum](https://github.com/Majed-allababedi/iphone-recovery/releases/download/v0.2.0/StorageRecovery-Windows-x64-Portable-AutoLog.zip.sha256) · [Release notes](https://github.com/Majed-allababedi/iphone-recovery/releases/tag/v0.2.0)

The portable package is unsigned. You need the Apple Mobile Device USB driver/service, a USB cable, and an Apple-signed IPSW for your exact iPhone model. Python and .NET are bundled; WSL is not required. Close other tools that might access the phone before starting.

## Use the app

1. Extract the entire ZIP to a writable folder and open `StorageRecovery.exe`. Keep its bundled folders alongside it.
2. Connect the iPhone in Recovery mode and click **Query Recovery** to identify it. This step does not write to the phone.
3. Select an Apple-signed IPSW for that model. It must be the same iOS version as the failed update or newer.
4. **If you don't already have a restore log for this iPhone and IPSW, run [Update without override](#which-update-button-should-i-use) first.** This is a real update attempt that writes to the phone, not a read-only log capture. When the attempt ends, the app automatically selects its `restore_*.log` in **Restore log** if the engine created it and your selection is unchanged. If the update succeeds, skip the override and go to step 6.
5. If the log shows `install_splat` and `Failed preallocation due to space`, the app suggests **Suggest Size**. Review the resulting value before choosing **Update with override**; the app never starts this second update on its own. If you already have a matching log from the same device and IPSW, select it directly and skip step 4.
6. Check for `Status: Restore Finished` and confirm that the phone boots. A full progress bar or `DONE` alone is not proof of success. Once you can open your data, back it up.

The engine writes restore logs next to the application. Remove device identifiers before sharing them. See the [portable guide](windows-ui/PORTABLE-README.md) for package details.

### Interface guide

| Control | What it does |
| --- | --- |
| **Device ECID** / **Query Recovery** | Reads the connected iPhone's identifier in Recovery mode and fills the field. Does not write to the phone. |
| **Signed IPSW** | Selects the Apple-signed firmware file for your exact iPhone model. |
| **Restore log** | Selects the log used by **Suggest Size**. You can browse for a prior log, or let **Update without override** fill the field with the new log it produces. |
| **Python executable** | Path to the Python interpreter used by the sizing helper. Leave it set to the bundled interpreter in the portable package. |
| **Declared size (MiB)** / **Suggest Size** | Calculates and fills the size to declare, without starting an update or writing to the phone. The field accepts a positive whole number for **Update with override**. |
| **Status and output** | The status line and the panel below it show activity, progress, and error messages. |

### Which update button should I use?

**Both buttons run the same update engine with the selected IPSW. Neither requests an erase, but both write to the phone and neither guarantees data preservation.**

| Button | Which size it uses | When to use it |
| --- | --- | --- |
| **Update without override** | The IPSW's original `Cryptex1,SystemOS` size. Ignores **Declared size (MiB)** even if it is filled in. | Run first if you need a restore log for this IPSW. Skip it if you already have a log from the same IPSW that shows the targeted failure. |
| **Update with override** | The value in **Declared size (MiB)**. This changes the size reported to the phone, not the IPSW file or the phone's storage capacity. The goal is to prompt iOS to free more space before installation. | Use when the log shows `install_splat` and `Failed preallocation due to space`. Click **Suggest Size** first if you need a value. |

If the phone returns to Recovery before entering Restore mode, changing the declared size will not address that failure: the update has not reached the stage where the override is applied.

### How Suggest Size chooses a value

**Without a restore log**, the [sizing helper](tools/suggest_cryptex_size.py) reads the actual `Cryptex1,SystemOSSize` from the IPSW and adds **748 MiB**. That offset comes from [3SENN's successful iPhone 15 Pro recovery](docs/how-it-works.md) on build `24A446`: the actual size was 5752 MiB and the declared size was 6500 MiB. For example, an iPhone 11 IPSW with an actual size of 5892 MiB yields a suggestion of **6640 MiB**. This is an example calculation, not a confirmed recovery result or a measurement of the phone's free space.

**With a restore log from a failed attempt using the same IPSW**, the helper uses the previous declared size and the logged required and available space instead of adding 748 MiB. If the log lacks those values, the helper reports an error rather than falling back to the default. Without a log, it also refuses to guess if the IPSW lists sizes for multiple device classes.

## Build the Windows interface

Run the following from the repository root on Windows with the .NET 8 SDK and `python` on `PATH`:

```powershell
dotnet build windows-ui/StorageRecovery.csproj -c Release
dotnet run --project windows-ui/tests/WorkflowTests.csproj -c Release -- python
```

This builds the interface and runs its workflow tests without a phone. It does not build or bundle the native engine; the portable packaging scripts expect a prepared local build tree.

## Credits and licenses

- **[Senne (@3SENN)](https://github.com/3SENN)** created the original recovery method, patch, and sizing helper. See the [original project and guide](https://github.com/3SENN/iphone-stuck-in-recovery-full-storage).
- The original iPhone Recovery Windows code and documentation are licensed under [Waqf General Public License 2.0](LICENSE). The [official Arabic text](licenses/Waqf-2.0-AR.txt) controls; the [English translation](licenses/Waqf-2.0-EN.txt) is provided for convenience.
- The inherited 3SENN documentation and helper tools remain under [CC0 1.0](licenses/3SENN-CC0.txt). The [patch](patches/LICENSE) remains LGPL-2.1-or-later, and [libimobiledevice's `idevicerestore`](https://github.com/libimobiledevice/idevicerestore) and other bundled components retain their own licenses.
