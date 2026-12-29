# AI apps in Bebrow

The Claude app, ChatGPT's desktop app, Cursor, Visual Studio Code and others can use Bebrow on your PC: open pages, read them, click, type, fill in forms, upload and download files, with your sign-ins. The app does the thinking, on the plan you have there. Bebrow needs no key and has no AI of its own.

It is off until you switch it on. This page is about the Windows version. The Mac and Linux version does not have it.

## Set it up

1. In Bebrow, press the three dots at the top right and choose **Connect an AI app**. Switch on **Let AI apps on this computer use Bebrow**.
2. Add Bebrow to your app:

<p align="center"><img src="images/connect.png" width="720" alt="The settings for connected apps, with a button for each app"></p>

| App | How |
|---|---|
| **Claude** (desktop app, every plan) | Press **Add to Claude**. The app opens and asks whether to install the extension Bebrow. |
| **ChatGPT** (desktop app) | There, open **Settings > MCP servers > Add server** and choose **STDIO**. Name it `Bebrow`, paste the command that **Copy the command** gives you, and put `--mcp` in the field for arguments. Then restart the app. |
| **Cursor** | Press **Add to Cursor** and agree there. |
| **Visual Studio Code** | Press **Add to VS Code** and agree there. The agent in its chat can use it. |
| **Antigravity and others** | **Copy the entry** gives the lines for the app's list of MCP servers. In Antigravity that is `%USERPROFILE%\.gemini\config\mcp_config.json`. |

   If **Add to Claude** does not open the Claude app: [download the extension](https://github.com/aauusshh/BeBrow/raw/download/Bebrow.mcpb) and open the file, or drag it into the Claude app under **Settings > Extensions**.

3. Ask for something in that app, for example: *In Bebrow, look up Pokhara on Wikipedia and tell me how high it lies.*
4. Bebrow asks whether the program may use it. After **Allow**, a window opens in which the app works.

**Fewer questions.** Two programs can ask, and each has its own switch:

- **Bebrow:** under **Settings > Connected apps**, choose **Do everything without asking** beside the app. [What that covers, and what it does not](#what-it-asks-and-what-stays-yours).
- **The app itself.** In its **Manual** mode the Claude app asks before it uses a tool. Press **Always allow** there and not **Allow once**, one time for each of Bebrow's six tools, or set all of them in its settings for Bebrow, under the permissions of the tools. In its **Auto** mode it seldom asks, but it may still check the tool that clicks and types, because Bebrow says truthfully that this tool can also delete things. (Read on its maker's pages on 29 December 2026.)

**What cannot connect:** the websites chatgpt.com and gemini.google.com, and phone apps. They only reach servers on the internet, and Bebrow does not open itself to the internet. For Microsoft's Copilot app no way was found. (Read on the makers' pages on 28 December 2026.)

## While an app works

- It has **a window of its own**. It does not see your other tabs, only how many there are. To hand one over, have it in front and say so in the app. Bebrow asks you once more.
- **A line above the page** says which app it is and what it does. **Stop** ends it at once, and nothing goes on until you press **Go on**.
- You can go on working in another window. The app takes neither your mouse nor your keyboard.
- When you close the app's window, what you allowed with **Allow** is forgotten. What you chose in the settings stays, and so do the sites you always allow.
- **Two pages side by side:** the app uses only the one you gave it, and the line says when that is the one beside yours.
- **Profiles** have a switch each. When several are open with it on, the app gets the one you opened last.

## What it asks, and what stays yours

Under **Settings > Connected apps** you choose for each app how much it may do on its own:

| | Reading | Clicking and typing | Sending, posting, forms, uploads, downloads |
|---|---|---|---|
| **Ask for each site** (at first) | asks once per site | asks once per site | asks each time |
| **Read any site, ask before clicking and typing** | without asking | asks once per site | asks each time |
| **Read, click and type on ordinary sites without asking** | without asking | without asking | asks each time |
| **Do everything without asking** | without asking | without asking | without asking |

The question about a site also has **Always allow on this site**. The sites you said that for are listed under the app, each with a button to remove it. Both are kept after Bebrow closes. Only you can change them: the page with the settings is closed to apps and to web pages.

**What "Do everything without asking" means for you.** You do not see the words before they leave. A web page can try to talk an AI into sending something away, and Bebrow finds only the common tricks. So it is off until you choose it, for one app at a time, and Bebrow says it in the settings as long as it is on. It covers ordinary sites. Files land in your download folder, and the app hears their names. A short notice about cookies that has no button for saying no is closed as well, and a small question of the page such as "Send it now?" is answered with yes.

**The rest is the same with every choice.** Bebrow decides it from the page itself. It does not ask the AI, because a page can talk an AI into anything.

| | |
|---|---|
| Deleting, agreeing to something, installing, booking, calling, handing something over, single keys that may be shortcuts | Each time |
| "Send", "OK" or Enter where the page is about paying, or where it answers a question about deleting, an account or terms | Each time |
| Saving a program | Each time, before anything of it is on your disk |
| Paying, signing in, opening accounts, passwords, codes | Yours. The place is marked on the page, and the app waits |
| Banks, payment services, trading, betting, password managers, pages that ask for a card | Closed to it |
| Government sites | Every button asks |
| Your router and other addresses at home | Asks for each. A page from the internet cannot lead there |
| Addresses the app put together that could carry something out, such as a mail address or a long code | You see the whole address first, unless you chose that nothing asks |

If a page holds text that gives orders to AI programs, also where you cannot see it, Bebrow shows it to you before the app reads it. If you let the app read it, every step after that asks, also on sites you always allow and with every choice, until you close the app's window.

## Files

- **Uploads come out of one folder.** You choose it once, in the settings or when an app first wants to upload. An app says the name of a file that lies directly in it. It cannot name another place, folders inside it do not count, and neither do links to other files. Without such a folder, choosing a file stays yours. Put only files there that an app may hand on: it can also hear what they are called.
- **With the first three choices** each upload and each download is asked about, by its name.
- **Downloads** go to your download folder, also when Bebrow otherwise asks you where to save.

## What it does not protect you from

- **What the app reads goes to the company behind it**, as if you had pasted it there. Do not let it read what they may not see.
- **An AI can be wrong or be fooled.** The rules above know many words in 18 languages, not all of them. On a page in another language, Bebrow asks once for each site, whatever you chose, because it cannot tell which button buys or deletes. A button that says something harmless and does something else gets through, once you let the app use that site. Watch it on sites that matter, and leave the rest closed.
- **Other programs of yours.** Only programs of your Windows account can reach Bebrow, and each needs your yes. A program that already runs on your computer with bad intentions has other ways to harm you.

You can take a yes back under **Settings > Connected apps > Allowed apps**, for the whole app or for one site.

## How much it uses

Everything an app reads counts toward the limits of your plan there. So Bebrow sends little:

- six tools instead of twenty or more, about 790 tokens for all of them. An app pays for that list in every conversation
- pages as text in which every link and field has a short name or number. Nothing you can see is left out to save space: menus and the foot of a page are only written closer together, and a long page comes in parts
- one fact out of a long page when the app asks for it, or a plain "Not found on this page"
- after a step, only what is new on the page
- several steps in one go

Measured on 29 December 2026 with six tasks on a made-up website, by a script that made the same decisions for both. The other column is Playwright's MCP server 0.0.88, a widely used way to connect an AI to a browser:

| Task | Bebrow | Playwright |
|---|---:|---:|
| Find a fact in an article | 991 | 4,357 |
| Fill in a form with 8 fields | 1,545 | 8,560 |
| Find the cheapest lamp in stock and put it in the basket | 2,342 | 9,570 |
| Copy a table with 12 rows | 1,420 | 7,757 |
| Read three articles in three tabs | 7,477 | 19,162 |
| Find a mail and write an answer without sending it | 2,442 | 8,078 |
| **Together** | **16,217** | **57,484** |

An earlier version needed 13,112 for the same six. It left out links that stood on the page twice, and with them words of the text. Now every word is there.

Both finished all six. The numbers are tokens of everything the AI reads and writes for one task, the list of tools included, counted with the public counter for OpenAI's models. Other models count a little differently. What the AI thinks to itself is not in it. `connect/bench` holds the script.

**Not compared:** Claude in Chrome, the extension of the maker of the Claude app. It needs a Chrome that is signed in to an account, so it could not be measured here.

## How much of a page arrives

On 28 December 2026, 48 real sites were opened in Bebrow on Windows, and what an app got was compared with what the browser shows, word by word. Four of them, eBay, Reddit, NASA and Amazon, gave the test machine an error or a check instead of the page, so 44 count:

- 7 of 125,637 words counted as missing. Four stood in a strip of share prices that runs across Onlinekhabar's page, two are Nepali endings written right behind a link, and one is white on white on Wikipedia's page about Pokhara.
- 20 of 13,395 links, buttons and fields were not listed. Most are links for people who use the keyboard, which show up only then, and frames around a link that is listed itself.

A page that moves can differ by a few words each time. In earlier runs that was a clock on Amazon, or "49 seconds ago" on GitHub.

What does not arrive: words inside pictures and videos, and parts of a page that come from another site, such as a video from YouTube in an article. The app is told that something is there. For pictures it can ask for a screenshot.

Some sites first check whether a person is there. Bebrow waits a few seconds, because most of these pass by themselves. If not, the app is told that this is yours to do.

## If it does not work

- **"Bebrow is not open, or connected apps are switched off"**: open Bebrow and look at the switch in the settings.
- **A new version of Bebrow** can go in while the app is open. The connection stays.
- **"Something typed in this page is not saved"**: the page would lose it, so Bebrow stayed there. Leave the page yourself, or let the app open the next one in a new tab.
- **The Claude app does not know uploads:** its extension is from before 29 December 2026. Press **Add to Claude** once more. After that it keeps up by itself.
- **The app does not know Bebrow:** close the app completely, also beside the clock, and start it again.
- **No question comes up:** you said **Not now** in the last ten minutes. Switch connected apps off and on again.
- **You moved or removed Bebrow:** apps that use the command look for it at the old place. Add it again.
- To take it out, remove the extension in the Claude app under **Settings > Extensions**, or the entry in the other app's list. Removing Bebrow removes nothing from other programs.
