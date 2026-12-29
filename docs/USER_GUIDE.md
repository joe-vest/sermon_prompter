# Sermon Prompter user guide

- [Quick start](#quick-start)
- [Opening and importing](#opening-and-importing)
- [Editing](#editing)
- [Slide reminders](#slide-reminders)
- [Reading mode](#reading-mode)
- [Timer and pace bar](#timer-and-pace-bar)
- [Colours and text](#colours-and-text)
- [Changing slides](#changing-slides)
- [Before the service](#before-the-service)
- [If something goes wrong](#if-something-goes-wrong)
- [Keyboard shortcuts](#keyboard-shortcuts)

## Quick start

1. Download `SermonPrompter.exe` from the
   [latest release](https://github.com/joe-vest/sermon_prompter/releases/latest), copy it to the laptop and
   double-click it. There's nothing to install.
2. Press **Open / Import** and choose your Word document.
3. Type your sermon length in **Target minutes**, if you want help with pacing.
4. Press **▶ Read**.
5. Drag up to scroll. Tap **▶ Start timer** when you begin.
6. To leave, tap the middle of the screen, then hold **Hold to exit** for half a second.

## Opening and importing

Press **Open / Import** and choose a Word (`.docx`), markdown (`.md`) or text (`.txt`) file.

The app makes its own copy in `Documents\Sermons` and never changes your original. This also means later changes
to the Word file don't appear in the app. Import it again to get them; you'll get a second copy, such as
"Grace (2)", and your earlier one is kept.

Word imports keep headings, bold, italic, underline, highlights and lists. Fonts, sizes and text colours aren't
kept, because reading mode has its own. If something else was left out, such as images, footnotes or comments,
a yellow message says so. Tables become plain text.

To reopen a sermon, press **Open / Import** and pick it from the `Sermons` folder. The app opens your last sermon
when it starts.

## Editing

![The editor](images/editor.png)

| Button | What it does |
| --- | --- |
| **B**, *I*, U | Bold, italic, underline |
| Coloured squares | Highlight the selected text. **✕** removes a highlight. |
| **Title**, **Heading**, **Quote**, **Body** | Set the style of the current paragraph |
| **• List** | Turn bullets on or off |
| **＋ Slide** | Add a slide reminder |
| **↶** **↷** | Undo and redo |
| **Find** | Search the sermon |

**Saving is automatic**, about two seconds after you stop typing. The bottom right corner shows when it last saved.

To rename a sermon, change the name in the **Sermon** box at the bottom and press Enter.

## Slide reminders

A slide reminder is a bright bar in your text that tells you to change the slide.

- Press **＋ Slide** to add one above the current paragraph, then type its name.
- To name it quickly, select some text first. The text stays where it is and also becomes the slide's name.
- You can also type reminders yourself, in Word or in the app: `[SLIDE]`, `[SLIDE 4]` or `[SLIDE: John 3:16]`.

On its own line, a reminder becomes a full-width bar. In the middle of a sentence, it becomes a coloured label.

Reminders are only for you. They don't change the slides on the screen.

## Reading mode

![Reading mode](images/reading.png)

Press **▶ Read** or F5. The text can't be selected or edited here, and the screen stays awake.

| To do this | Do this |
| --- | --- |
| Scroll | Drag up or down, anywhere on the text |
| Show or hide the controls | Tap the middle of the screen, or press Esc |
| Move two lines | Up or Down arrow. Hold to keep going. |
| Move most of a screen | Page Up or Page Down, Left or Right arrow, Space, or a clicker |
| Leave | Show the controls, then hold **Hold to exit** for half a second |

Taps near the left and right edges do nothing, so your hands can rest there.

**The reading guide** is the softly highlighted band, three lines tall. Keep the lines you're reading inside it.
Your eyes stay in one place, and the pace bar stays accurate.

**Your place is remembered.** If you leave or the laptop restarts, press **Read** again and choose **Resume where
I left off** or **Start from the beginning**. Starting from the beginning also resets the timer.

## Timer and pace bar

The bottom right corner shows the clock and timer. Tap **▶ Start timer** when you begin. To pause or reset it,
tap the middle of the screen for the controls. Reset has to be held for half a second.

The pace bar appears when you've set a target length and started the timer. Set the target with **Target minutes**
in the editor, or with **−** and **+** in the reading controls.

- **The coloured bar** is how far through the sermon you are, counted in words.
- **The tick mark** is where you should be by now.
- **The label** says how you're doing: "on pace", "3 min behind" or "2 min ahead".

If the bar hasn't reached the tick, you're behind. If it's past the tick, you're ahead. The bar turns amber when
you're behind and blue when you're ahead. It gives no verdict in the first two minutes.

## Colours and text

![The reading controls and the Colours & text panel](images/appearance.png)

In reading mode, tap the middle of the screen. **A−** and **A+** change the text size, and **Brightness** dims or
lifts the whole page. Changing the size keeps your place.

Press **Colours & text** for the rest:

- **Backgrounds:** White, Paper, Sepia, Light grey, Dark grey and Black.
- **Font, line spacing and side margins.**
- **Hide guide** or **Show guide** for the highlighted band.
- **Custom colours:** choose **Background** or **Text**, move the sliders, then type a name and press **Save**.
  A warning appears if the text would be hard to read.

Your choices are remembered and used for every sermon.

## Changing slides

If your slides run in ChurchSlides or [FreeShow](https://freeshow.app) on another computer, you can see them and move
them forward and back from reading mode. Both computers must be on the same network.

### Set it up once

**On the slides computer,** for ChurchSlides:

1. Open **Settings > This computer**, turn on the phone remote and set an **App password**.
2. If Windows asks whether to allow ChurchSlides on the network, allow it.

For FreeShow:

1. Open **Settings > Connection** and turn on **API**.
2. Click **API**, open its options and set a password. This is wise on a shared network.
3. If Windows asks whether to allow FreeShow on the network, allow it.

Don't reuse an important password, because Sermon Prompter stores it unencrypted.

**On the laptop:**

1. In the editor, press **Slides**, then choose **FreeShow** or **ChurchSlides**.

   ![Slides setup](images/slides-setup.png)

2. Enter the slides computer's name or IP address, and the password. To find the IP address, open Command Prompt
   on that computer, type `ipconfig` and look for **IPv4 Address**. The name is often more dependable, because IP
   addresses can change.
3. Press **Test**. It should say "Connected".
4. Press **Save**.

Each app keeps its own address and password, so you can switch between them. To remove the slides from reading mode,
choose **Off**.

### Use it

Three cards appear at the bottom left of reading mode: the previous slide, the current one with a thick outline, and
the next one. Tap the previous or next card to go there. The cards also follow when someone changes the slide at the
other computer.

- **ChurchSlides** cards show a picture of each slide, or its words if there's no picture. A coloured label means that
  card leads to a different show, and gives the show's name.
- **FreeShow** cards show each slide's words. A card with only an arrow still works; the app just can't tell which slide
  comes next, such as at the end of a show.

Messages appear beside the cards:

| Message | What it means |
| --- | --- |
| **(didn't change)** | The press arrived but the slide stayed the same. You may be at the first or last slide, or FreeShow's output may be locked. |
| **Tap again to show the next item** | FreeShow has selected the next item but isn't showing it yet. |
| **Not presenting** | ChurchSlides isn't in Live or Rehearse, so the slides can't move. |
| **The screen is black**, **The screen is clear** or **The logo is showing** | ChurchSlides isn't showing the slide itself at the moment. |
| **Can't reach FreeShow** or **Can't reach ChurchSlides** | The connection was lost. The app keeps trying to reconnect. |
| **Check the slide before pressing again** | The press may or may not have arrived. Look at the screen first, so you don't skip a slide. |
| **Wrong password** | Correct the password in the **Slides** window. |

**Moving on to the next show in FreeShow.** FreeShow itself needs two presses to leave a show: one to select the next
item and one to show it. Sermon Prompter sends the second for you when the next item is a show with slides. For anything
else, such as a section heading, a video or a picture, tap again yourself.

## Before the service

- [ ] Plug the laptop in. The app keeps the screen on, but it can't help with a flat battery.
- [ ] Turn on Focus Assist (Do Not Disturb in Windows 11) so notifications don't appear.
- [ ] Open the right sermon and check the target minutes.
- [ ] Press **Read**, then check the text size and colours in the room's light.
- [ ] If you control the slides, tap the next card and then the previous one, and watch the screen.
- [ ] Go back to the start of the sermon and check the timer isn't already running.

## If something goes wrong

**The app closed, or the laptop restarted.** Open it again. It loads your last sermon; press **Read**, then
**Resume where I left off**. A running timer keeps counting while the app is closed.

**I edited something by mistake.** Press **↶** to undo. If you've closed the app since, look in `Documents\Sermons`
for a file ending in `.md.bak`. It's the sermon as it was before your most recent round of edits. To use it, copy
it somewhere else, remove `.bak` from the end of its name, then import it.

**It says "NOT SAVED - will retry".** The app couldn't write the file, perhaps because the disk is full or another
program has the file open. Keep the app open until it says "Saved".

**There's no pace bar.** It needs a target length and a started timer.

**The Slides test fails.** Check these in order:

1. FreeShow is open with its API turned on, or ChurchSlides is open with its phone remote on and an App password set.
2. The address and password are right. If the name doesn't work, try the IP address.
3. Both computers are on the same network. Guest Wi-Fi often stops devices from reaching each other.
4. Windows Firewall on the slides computer allows the app. On Windows, this is set separately for private and
   public networks.
5. If you changed the app's port, add it to the address, like `192.168.1.20:5507`. The usual ports are 5506 for FreeShow and
   8088 for ChurchSlides.

**Windows warns about an unknown app.** The app isn't signed by a registered publisher. If you
downloaded it from this project's releases page, choose **More info**, then **Run anyway**.

**To update the app,** close it and replace `SermonPrompter.exe` with the new one. Your sermons and settings are
stored separately, so they stay.

## Keyboard shortcuts

| Editor | |
| --- | --- |
| Ctrl+O | Open or import |
| Ctrl+S | Save now |
| Ctrl+B, Ctrl+I, Ctrl+U | Bold, italic, underline |
| Ctrl+L | Add a slide reminder |
| Ctrl+F | Find |
| Ctrl+Z, Ctrl+Y | Undo, redo |
| F5 | Reading mode |

| Reading mode | |
| --- | --- |
| Down, Up | Two lines forward or back |
| Page Down, Right, Space, Enter | Most of a screen forward |
| Page Up, Left, Backspace, Shift+Space | Most of a screen back |
| Esc | Show or hide the controls |
