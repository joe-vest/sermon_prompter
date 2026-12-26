# Sermon Prompter

A small Windows app for reading sermon manuscripts from a touchscreen laptop. Import from Word, make
last-minute edits, then read in a full-screen mode that can't be changed by accident.

Needs 64-bit Windows 10 or later. Nothing else has to be installed.

## Using it

1. **Open / Import** a `.docx`, `.md` or `.txt` file. The app works on its own copy in `Documents\Sermons`
   and never changes the original. Changes save by themselves.
2. Edit as needed. **+ Slide** adds a slide reminder.
3. Set **Target minutes** if you want the pace bar, then press **Read** (F5).

### Slide reminders

Type `[SLIDE]`, `[SLIDE 4]` or `[SLIDE: John 3:16]`, in Word or in the app. On its own line it becomes a
full-width bar in reading mode. Within a sentence it becomes a coloured label.

### Reading mode

| To do this | Do this |
| --- | --- |
| Scroll | Drag up or down |
| Next / previous screen | Tap the right / left edge, or use Page Down/Up, arrows, Space or a clicker |
| Show or hide the controls | Tap the middle, or press Esc |
| Leave | Hold **Hold to exit** for half a second |

**Colours & text** has the background presets, custom colours, font, spacing, margins and reading guide.
The arrows at the screen edges mark the reading guide: keep the line you're reading level with them, and
the pace bar will be accurate. The bar fills with your position, and the tick shows where the time says
you should be.

### Before the service

- Plug the laptop in. The app keeps the screen awake, but can't help with a flat battery.
- Turn on Focus Assist so notifications don't pop up.
- Open the sermon and check the size and colours in the room's light.

## Building

Needs the .NET 10 SDK.

```powershell
dotnet test       # UI tests briefly open full-screen windows
./publish.ps1     # creates publish\SermonPrompter.exe
```

Settings, including your place in each sermon, are in `%AppData%\SermonPrompter`. Set `SERMONPROMPTER_HOME`
to a folder to keep sermons and settings there instead.
