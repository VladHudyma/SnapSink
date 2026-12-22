# SnapSink

A small Windows tray app that turns a pile of screenshots into decisions.

![SnapSink main window](docs/screenshot.png)

Screenshots are easy to take and easy to forget. SnapSink catches each one, reads the text on it, guesses what it is, and later reminds you to file it or throw it away.

## Download

**[Download SnapSink.exe](https://github.com/VladHudyma/SnapSink/releases/latest/download/SnapSink.exe)**, put it in any folder and run it. There is no installer.

Windows may show a blue SmartScreen window because the file is not signed. To start the app anyway, choose **More info**, then **Run anyway**.

## What it does

- **Catches** new shots from the Windows Screenshots folder, the clipboard and any other folder you add. Duplicates are skipped.
- **Reads** the text offline with the OCR engine built into Windows. The app never sends your images or text anywhere.
- **Guesses the type**: receipt, bug, task, chat or junk. You can correct it with one click.
- **Files or discards**: nothing moves until you confirm. Discarded shots go to the Recycle Bin.
- **Reminds** you when it is time to sort: in an hour, this evening, tomorrow or at a date you choose. Everything that is due arrives in one small window.

## Make it yours

- Pick a folder for every type, or create a new one from the folder dialog.
- Add your own types with their own keywords, folder and reminder delay.
- Use the interface in English or Russian. The light or dark theme follows Windows.

## Requirements

- Windows 10 (version 1803 or later) or Windows 11
- Nothing to install: the app is a single small executable and uses the .NET Framework that comes with Windows

Text recognition covers the languages installed in Windows. If English or Russian is missing, Settings shows how to add it.

## Shortcuts

| Key | Action |
| --- | --- |
| Arrow keys | Move between shots |
| Enter | Move the shot to its folder |
| Delete | Send the shot to the Recycle Bin |

## Build

You need the .NET SDK.

```
dotnet build src -c Release
```

The result is `src/bin/Release/net472/SnapSink.exe`.

Run the checks:

```
dotnet run --project tests
```

The recognition checks expect both English and Russian OCR to be installed in Windows.

## Where data lives

Settings and the list of pending shots, including their recognized text, are stored in `%APPDATA%\SnapSink\data.json`. To keep them elsewhere, start the app with `--data <folder>`.

## Good to know

- Shots taken while SnapSink is not running are not picked up later.
- The type is guessed from keywords and patterns, so it can be wrong.
