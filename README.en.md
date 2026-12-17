# MMCSS Tweaker

[Русский](README.md) · **English** &nbsp; | &nbsp; [User guide](docs/guide.en.md) · [Build](#build) · [License](LICENSE)

MMCSS Tweaker lets you configure the Windows Multimedia Class Scheduler Service (MMCSS), audio tasks and network adapter settings. It detects the driver type, estimates thread priorities and saves a backup before writing changes.

**Windows 11 · x64 and ARM64.** Changing settings requires administrator privileges. If you don’t have .NET Desktop Runtime 10 installed, choose **Standalone** for your architecture.

![System page with sample NDIS settings](docs/images/system-en.png)

## Getting started

Standalone bundles .NET and WPF. The first launch takes longer while the runtime extracts files to a local cache.

1. Open **Backups**, select **Create backup** and note the filename.
2. Check the detected driver above the settings. Choose **Auto-optimize** or edit individual fields.
3. Review [what the profile changes](docs/guide.en.md#profiles), select **Apply changes** and restart Windows.
4. To undo the changes, [restore your backup](docs/guide.en.md#restore).

## Documentation

[Editor settings](docs/guide.en.md#editor) · [NDIS and NetAdapterCx](docs/guide.en.md#network) · [Command line](docs/guide.en.md#cli)

## Build

On Windows 11 with the stable .NET 10 SDK and PowerShell 7, run these commands from the repository root.

```powershell
./scripts/build.ps1
./scripts/publish.ps1
```

The first command builds the solution, runs xUnit tests and checks the WPF interface with test data. The second produces four executables and `SHA256SUMS.txt` in `artifacts/release`. To publish one architecture, pass `-Runtime win-x64` or `-Runtime win-arm64` to the publish script.

## Developers

- **arsenza** · [GitHub](https://github.com/arsenzaaa) · [Telegram](https://t.me/arsenzaa)
- **Seniro** · [GitHub](https://github.com/Seniroad)

[GNU GPL v3](LICENSE)
