# Clipboard Sanitizer

A Windows tray app that removes API keys and other private details from anything you copy, before you paste it. It works on text and screenshots, and nothing leaves your PC.

## Start it

Run `dist\ClipboardSanitizer.exe`. A green shield appears near the clock. It starts with Windows from then on; if you move the file, run it once from the new place.

## What it does

- **Copied text:** `my key is sk-…` becomes `my key is [API_KEY]`. Formatting is dropped when something was hidden, because the formatted copy holds the same secret.
- **Screenshots on the clipboard** (Win+Shift+S, Print Screen): private parts are covered with solid black boxes.
- **Ctrl+Alt+Z** puts the original back on the clipboard. It is kept in memory for 60 seconds; a restored original is cleaned again after another 60.
- The original is also removed from Win+V history.

It hides API keys, login tokens, private keys, labelled passwords (`password: …`), payment cards, emails, phone numbers, Aadhaar, PAN, UPI, IFSC, and any words you add.

Right-click the shield to pause it or open Settings. There you can switch kinds off, add your own words, ignore apps, change the shortcut, and also clean saved screenshot files (off by default, because it replaces the file).

## Limits

- **Look at a screenshot before you share something important.** Text recognition can miss small, blurry or unusual text. The notice tells you when it noticed a line it could not read, but it cannot notice everything.
- Checking a screenshot takes about half a second, or a little over a second for a full screen of text. Pasting sooner pastes the original.
- Another clipboard program, or Windows clipboard sync, may take the original before it is cleaned.
- Names, addresses and passwords without a label are only hidden if you add them to your own words. Those words are stored as plain text in `%APPDATA%\ClipboardSanitizer\settings.json`.
- Screenshot files saved by Windows are not changed unless you switch that on.

## Change it

Needs the .NET 10 SDK. `sh test.sh` builds and runs all tests. To rebuild the program, exit it first, then:

```powershell
dotnet publish src/Sanitizer.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
```
