# Security

Bebrow is experimental. Please do not use it for banking, health records or anything else where a mistake would be costly.

## What protects you

- Web pages run in Chromium's sandbox. Bebrow will not start without it, and it drops any switch that would turn it off.
- Every site gets its own process, embedded frames included.
- There is no way past a certificate error.
- Camera, microphone, location, notifications, reading the clipboard and screen sharing ask, and the answer lasts until you close Bebrow. "Always allow" keeps it, for sites with encryption only, never in private windows and never for the screen.
- An extension can see what its rights allow. Bebrow asks before it adds one and says what that is. It does not check a signature here, nor what the extension does.
- A page opened from your disk cannot read your other files unless you allow it for that page.
- Links that open other programs ask first. Addresses that imitate another site by foreign letters or a name before an @ are shown for what they are.

## What does not

- **The engine is behind.** Qt WebEngine 6.12.1 is based on Chromium 140 with security fixes up to 157. Chrome is at 159. Fixes reach Bebrow only when Qt releases them and you update.
- **Bebrow does not update itself.** Run `python run.py --update` now and then, or fetch a new build.
- **No list of dangerous sites and no malware scan.** Chrome checks addresses and downloads against Google's Safe Browsing. Bebrow does not.
- There has been no outside security review.

## Reporting

If this repository has **Security > Report a vulnerability**, please use that. If not, open an issue that says only that you found something, without any details, and you will be told where to send them.
