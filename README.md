<img src="docs/images/icon.png" alt="" width="96">

# Sermon Prompter

A small Windows app for preaching from a touchscreen laptop. Import a manuscript from Word, make last-minute
edits, then read it in a full-screen mode that can't be changed by accident.

![Reading mode, with the reading guide, a slide reminder and the slide cards](docs/images/reading.png)

**[Read the user guide](docs/USER_GUIDE.md)** for how to use it.

## Download

Get `SermonPrompter.exe` from the [latest release](https://github.com/joe-vest/sermon_prompter/releases/latest),
copy it to the laptop and run it.

The app isn't signed, so Windows may warn about an unknown app the first time. Choose **More info**, then
**Run anyway**.

## What it does

- **Imports** Word (`.docx`), markdown and plain text. It works on a copy, so the original is never changed.
- **Edits** with bold, italic, underline, four highlight colours, headings, quotes and lists. Changes save
  by themselves.
- **Slide reminders** stand out in the text, so you know when to change slides.
- **Reading mode** scrolls by touch, mouse, keyboard or clicker. The text can't be selected or edited there.
- **A reading guide** softly highlights three lines a third of the way down the screen.
- **A clock, timer and pace bar** show whether you're on track for your target length.
- **Adjustable appearance:** paper, sepia, grey, dark and custom colours, plus font, size, spacing and brightness.
- **Slide control:** see the previous, current and next slide, and move them, in ChurchSlides or
  [FreeShow](https://freeshow.app) on another computer.
- **Picks up where you left off** if the app or laptop restarts part-way through.

## Requirements

64-bit Windows 10 or later. The app is one `.exe` with everything it needs inside, so nothing has to be installed.

## Building the app

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/joe-vest/sermon_prompter.git
cd sermon_prompter
./publish.ps1
```

This creates `publish\SermonPrompter.exe` (about 61 MB). Copy that one file to the laptop and run it.

## Where things are kept

| What | Where |
| --- | --- |
| Sermons, as markdown | `Documents\Sermons` |
| Settings, and your place in each sermon | `%AppData%\SermonPrompter\settings.json` |
| Error log, if anything goes wrong | `%AppData%\SermonPrompter\errors.log` |

The FreeShow and ChurchSlides passwords are stored unencrypted in the settings file, so don't reuse an important one.

Set the `SERMONPROMPTER_HOME` environment variable to a folder to keep all of this there instead. That's handy
for testing.

## Development

```powershell
dotnet test                      # UI tests briefly open full-screen windows
dotnet format
dotnet build -warnaserror
```

| Folder | Contents |
| --- | --- |
| `src/SermonPrompter.Core` | Sermon model, Word and markdown conversion, pacing, colours, settings and the FreeShow client. No UI. |
| `src/SermonPrompter.App` | The WPF app: editor, reading mode and FreeShow setup |
| `tests/SermonPrompter.Tests` | xUnit tests, including UI, touch and a stand-in FreeShow server |

Imports, the editor and saved files all pass through one model, `SermonDocument`, so a new format or feature
only has to support that.

Sermons are saved as ordinary markdown. Underline is `<u>`, yellow highlight is `==text==`, and other highlights
are `<mark class="green">`, with `pink` and `blue` as the alternatives.

Built with [Markdig](https://github.com/xoofx/markdig) and the
[Open XML SDK](https://github.com/dotnet/Open-XML-SDK).

## License

[MIT](LICENSE). The libraries inside the `.exe` have their own licenses, listed in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
