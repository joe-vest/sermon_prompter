# Sermon Prompter

A small Windows app for reading sermon manuscripts from a touchscreen laptop. Import from Word, make
last-minute edits, then read in a full-screen mode that can't be changed by accident.

Needs 64-bit Windows 10 or later. Nothing else has to be installed.

## Using it

1. **Open / Import** a `.docx`, `.md` or `.txt` file. The app works on its own copy in `Documents\Sermons`
   and never changes the original. Changes save by themselves.
2. Edit as needed. **+ Slide** adds a slide reminder above the current paragraph. Select some
   text first to use it as the slide's name.
3. Set **Target minutes** if you want the pace bar, then press **Read** (F5).

### Slide reminders

Type `[SLIDE]`, `[SLIDE 4]` or `[SLIDE: John 3:16]`, in Word or in the app. On its own line it becomes a
full-width bar in reading mode. Within a sentence it becomes a coloured label.

### Reading mode

| To do this | Do this |
| --- | --- |
| Scroll | Drag up or down |
| Move two lines | Down / Up arrow |
| Move most of a screen | Page Down/Up, Right/Left arrow, Space or a clicker |
| Show or hide the controls | Tap the middle, or press Esc |
| Leave | Hold **Hold to exit** for half a second |

**Colours & text** has the background presets, custom colours, font, spacing, margins and reading guide.
The reading guide is a softly highlighted band, three lines tall, a third of the way down the screen. Keep
the line you're reading inside it, and the pace bar will be accurate. The bar fills with your position, and
the tick shows where the time says you should be.

### Changing slides in FreeShow

Reading mode can move the slides in [FreeShow](https://freeshow.app) on another computer.

1. In FreeShow, open **Settings > Connection** and turn on **API**. Click it to set a password, which is
   wise on a shared network.
2. In Sermon Prompter, press **FreeShow**, enter that computer's name or IP address, and press **Test**.

Two large buttons and the current slide then appear at the bottom of reading mode. A press is never sent
twice: if the connection drops, the app says so and leaves it to you. The password is stored unencrypted in
the settings file.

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
