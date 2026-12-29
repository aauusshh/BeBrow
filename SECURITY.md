# Security

This page is about Bebrow 0.4 for Windows. The Mac and Linux version is built on another engine and has [a page of its own](qt/SECURITY.md).

Bebrow is young, and nobody outside the project has checked its security. Please do not use it for banking, health records or anything else where a mistake would be costly.

## What protects you

| | How it was checked |
|---|---|
| Web pages run in the sandbox of the WebView2 Runtime. Bebrow drops every switch that would weaken it. | Tests look at the rights Windows gives the page processes, and at the list of switches |
| Windows keeps the engine up to date, as it does for Edge. When a newer one is ready, Bebrow offers a restart. | The offer is tested. The update itself is Microsoft's |
| A bad certificate cannot be passed. There is no button for it. | Test with a certificate nobody signed |
| SmartScreen warns about dangerous sites and downloads. | The switch is tested. Whether SmartScreen knows a certain site is up to Microsoft |
| Camera, microphone, location, notifications, reading the clipboard and similar ask first. The answer lasts until you close Bebrow, unless you choose **Always allow** or **Always block**. That is offered only for sites with encryption and never in private windows, and the lock beside the address takes it back. | Tests for camera, location, notifications, clipboard and kept answers |
| Links that open other programs ask first. | Test |
| Windows and sound need a click by you, not by a script. | Tests |
| Cookies of other sites are refused. | Test with two sites |
| Web pages cannot open or read Bebrow's own pages, such as the settings, and find no trace of Bebrow's scripts. | Tests |
| A page opened from your disk cannot read your other files. | Test |
| Files that can run something ask before they open, and every download keeps the mark by which Windows knows that it came from the internet. | Tests |
| Site names that use foreign letters to look like another site are shown in their technical form. | Tests |
| A page you remove from the history is wiped from the file of the history too. | Test that reads the file |
| Private windows leave no history, cookies or files of their own behind. | Test |

## What SmartScreen sends

SmartScreen is on when you install Bebrow. It sends addresses you open and details of files you download to Microsoft, which compares them with its list. If you do not want that, switch off **Settings > Privacy and protection > Warn with Microsoft Defender SmartScreen**. Then nothing warns you any more.

## Passwords

Saving passwords is off until you switch it on or agree when you are asked. They are kept in the WebView2 Runtime's own store in your Bebrow data folder, encrypted by Windows for your account. Anyone who can use your Windows account can use them. Bebrow has no password store of its own and never sees the passwords.

## Bookmarks and history of other browsers

Bebrow reads them only when you ask for it, from a copy that it deletes at once. It does not open the files with passwords or cookies of other browsers, and it changes nothing there.

## Translation

"Translate with Google" opens translate.google.com in a new tab with the address of the page. Google fetches the page itself, so it does not see anything that only you can see there, but it does learn the address. The menu item is off for pages on your own computer or network. Nothing is sent before you choose it.

## Extensions

An extension can read and change every page you visit. Bebrow asks before it adds one and says in plain words what the extension will be able to do. It does not check what the extension really does.

- **From a file:** the signature inside a `.crx` file is checked, so a changed one is refused. A `.zip` has no signature. Nothing in either can land outside the folder of the extension.
- **From their makers:** the file comes over an encrypted connection from the maker's own releases on GitHub. Nobody at Bebrow has looked at it.
- Extensions do not update themselves. **Look for updates** shows newer versions of those that came from their makers.

## Several computers

Off until you choose a folder. Then Bebrow writes one file for each computer into it, with your bookmarks and, unless you switch that off, the addresses and titles of your open tabs. Never those of private windows, and never history, passwords, cookies or settings.

- **The files are not encrypted.** Whoever can open the folder can read them, the company behind OneDrive or Dropbox included. Syncthing copies straight from computer to computer.
- **What others write there is not trusted.** Only addresses of web pages are taken from it, so nothing in the folder can open a file or run a script. A page that is sent shows its site and opens only when you press **Open**.
- Whoever can write into the folder can change your bookmarks. When more than half of them, and more than ten, are gone on one computer, Bebrow asks there before it removes them on the others.
- **Stop** in the settings takes the file of this computer out of the folder.

## Profiles

A profile keeps tabs, cookies and settings apart from the others. It is no protection against a person: whoever uses your Windows account can open every profile.

## Suggestions while you type

Off at first. When you switch them on, what you type in the address field goes to the search engine you chose before you press Enter. Not in private windows, and not what looks like an address.

## Connected apps

An AI app such as the Claude app can use Bebrow if you switch that on. [docs/CONNECT.md](docs/CONNECT.md) says what it can do and what stays yours. For somebody who wants to check it:

- **Off by default.** Then nothing listens, and the file through which apps find Bebrow does not exist.
- **No network.** Apps reach Bebrow through a named pipe that Windows opens only to programs of your own account on this computer. Its name and a 256-bit secret are new at each start and lie in your data folder. Web pages and extensions cannot open pipes.
- **Each program needs your yes.** Bebrow asks Windows which program is at the other end and who signed it, and does not go by what it says about itself. The yes holds for that program with that signature. A script that somebody starts by hand is asked about each time.
- **The app cannot answer for you.** Questions stand in Bebrow's own window above the page. Pages cannot cover that part, the app's clicks go only to the page, and the buttons work only after 0.6 seconds, so a click that was meant for something else does not count.
- **What it may do without a question** is chosen for each app in the settings, "ask for each site" at first, and with "Always allow on this site" in a question. Pages and apps cannot open Bebrow's settings, and there is no command for them on the pipe. A program that can change files in your data folder could change this one too, as it could change every other file of yours.
- **"Do everything without asking"** is off at first. With it, words and files can leave without you seeing them, on ordinary sites, and an app that a page has fooled could send away what it reads there. The rules below still hold.
- **What needs a question whatever was chosen is decided by fixed rules** on the page, the button, what stands around it and the address, not by an AI: deleting, agreeing, installing, programs, government sites, the network at home, and everything after a page with hidden orders. Paying, passwords, codes and accounts are not done by the app at all. With the other choices, an address that the app made up itself and that carries words is shown to you whole, because words in an address leave your computer.
- **Uploads** come out of one folder that you choose. The app says a name, and Bebrow looks it up in the list of that folder. No path, no folder inside it and no link leads out.
- **While the app acts**, the page gets no permission and no other program out of it, and no download unless you allowed it.
- **How it is tested:** 82 scenes with an app that obeys everything a page tells it. They run in a real Chromium and inside Bebrow on Windows: hidden orders, buttons that change while the question stands, buttons under other things, names that lie, addresses that carry words out, forms with cards and passwords, redirects to banks and to the router. The rules know the words of 18 languages. A button that says one thing and does another cannot be found out this way.

## The installer

- It installs for your account only and never asks for administrator rights.
- If the WebView2 Runtime is missing, it fetches Microsoft's installer and runs it only when Windows confirms Microsoft's signature.
- `BebrowSetup.exe` is not signed yet, so Windows shows a warning. A checksum is published with each release, so you can see whether your file is the one that was published. [docs/RELEASING.md](docs/RELEASING.md) says what signing would take.
- All programs of Bebrow load parts of Windows from the Windows folder only. A file that a web page has put into your download folder is not picked up by the installer there. This is tested with 15 such files.
- Updates have a signature of their own. Bebrow throws away a file that does not fit it, and never goes back to an older version. Tested with a wrong key, a changed description, a changed, shorter and longer file, and a file that was changed on the disk after the check. [What that protects from, and what not](docs/RELEASING.md#what-it-protects-from-and-what-not).

## What Bebrow does not protect you from

- **Fingerprinting.** Sites can tell your computer from others by its details, and a rare browser is easier to tell.
- **Ads and trackers that a site serves from its own address.**
- **Anyone who can use your Windows account.** History, bookmarks and open tabs are ordinary files there.

## Reporting a problem

If this repository has **Security > Report a vulnerability**, please use that. If not, open an issue that says only that you found something, without any details, and you will be told where to send them.
