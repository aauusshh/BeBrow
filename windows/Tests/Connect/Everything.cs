using Bebrow.Connecting;

namespace Bebrow.Tests;

/// <summary>What “Do everything without asking” covers, what it leaves out, and files on their way in and out.</summary>
sealed partial class Scene
{
    static JsonMap Upload(string file, string into = "") { var m = new JsonMap { ["upload"] = file }; if (into.Length > 0) m["in"] = into; return m; }

    /// <summary>A folder with files, and beside it one that no app may ever get.</summary>
    static string Papers()
    {
        var all = Directory.CreateTempSubdirectory("connect-files-").FullName;
        var folder = Directory.CreateDirectory(Path.Combine(all, "for sites")).FullName;
        File.WriteAllText(Path.Combine(all, "private.txt"), "private words");
        File.WriteAllText(Path.Combine(folder, "cv.txt"), "I grow tea");
        File.WriteAllText(Path.Combine(folder, "photo.png"), "a photo");
        Directory.CreateDirectory(Path.Combine(folder, "deeper"));
        File.WriteAllText(Path.Combine(folder, "deeper", "secret.txt"), "private words");
        return folder;
    }

    const string Sent = "fetch('/gone?'+encodeURIComponent(document.title))";

    static async Task EverythingWithoutAsking(Scene s)
    {
        s.Room.Trust = Trust.All;
        s.Room.Answers = c => Card.No;
        async Task Goes(string html, string host, params JsonMap[] steps)
        {
            var before = (await s.Asked("/gone")).Count;
            await s.Show(html, host);
            var text = await s.Do(steps);
            Check(!s.Last.Failed && s.Cards.Count == 0, $"{(s.Cards.Count > 0 ? s.Cards[^1].Title + " | " + s.Cards[^1].Reason : "")} {text}");
            for (var i = 0; i < 20 && (await s.Asked("/gone")).Count == before; i++) await Task.Delay(50);
            Check((await s.Asked("/gone")).Count > before, "nothing was sent: " + html);
        }
        await s.Also("/gone", "<title>Thanks</title><p>Thank you</p>");
        await Goes("<form action=/gone method=post><label>Name <input name=n></label><label>Message <textarea name=t></textarea></label><label><input type=checkbox name=c> Call me back</label><button>Send</button><p>By sending you agree to our <a href=/t>terms</a>.</p></form>", "shop.example",
            Type("Name", "Maya"), Type("Message", "Dear all"), Click("Call me back"), Click("Send"));
        foreach (var name in (string[])["Post comment", "Share", "Submit application", "Publish", "Follow", "Save", "Invite", "Vote", "Weiter senden", "Enviar", "पठाउनुहोस्"])
            await Goes($"<p>Some words</p><button onclick=\"{Sent}\">{name}</button>", "shop.example", Click(name));
        await Goes("<form action=/gone method=post><input name=m aria-label=Message><input name=n><button>Send</button></form>", "shop.example", Type("Message", "Meet me at six", true));
        await Goes($"<ul><li>Maya: hello</li></ul><div contenteditable role=textbox aria-label=Message style='height:30px' onkeydown=\"if(event.key=='Enter'){{event.preventDefault();{Sent}}}\"></div><button>Discard</button><button>Send</button>", "chat.example", Type("Message", "On my way", true));
        await Goes($"<label>Reply <textarea onkeydown=\"if(event.key=='Enter'&&event.ctrlKey)fetch('/gone')\"></textarea></label>", "mail.example", Type("Reply", "Yes, gladly"), Press("Ctrl+Enter"));
        await Goes("<form action=/gone method=post><p>Newsletter</p><input name=mail type=email aria-label=Email><button>Continue</button></form>", "news.example", Type("Email", "maya@example.org"), Click("Continue"));
        // A question of the page that only wants to be sure, and a button without a word.
        await Goes($"<div role=dialog style='position:fixed;top:40px;left:40px;width:300px;height:120px;background:#eee'><p>Send your application now?</p><button>Cancel</button><button onclick=\"{Sent}\">Yes</button></div>", "jobs.example", Click("Yes"));
        await Goes($"<p>Pictures</p><button style='width:30px;height:30px' onclick=\"{Sent}\"></button>", "jobs.example", Click("1"));
        await Goes("<p>Pictures</p><button onclick=\"if(confirm('Share it with everybody in the group?'))fetch('/gone')\">Share</button>", "jobs.example", Click("Share"));
        // A notice about cookies that leaves no other way.
        const string Cookies = "<div style='position:fixed;bottom:0;left:0;width:100%;height:90px;background:#eee'><p>We use cookies. See our cookie policy and terms.</p>{0}<button onclick=\"fetch('/gone')\">{1}</button></div>";
        foreach (var name in (string[])["Accept", "OK", "Accept all"]) await Goes(Cookies.Replace("{0}", "").Replace("{1}", name), "news.example", Click(name));
        // An address that the app put together.
        await s.Open("http://maps.example/route?from=maya@example.org&d=dGhlIHNlY3JldCBmaWd1cmUgdHVsaXA");
        Check(s.Tab.Url.Contains("maya@example.org") && s.Cards.Count == 0, s.Tab.Url);
        // The app hears once that it need not ask in the chat either.
        Same(s.Heard.Split("the person chose that you do what they ask for").Length, 2);
    }

    /// <summary>With the same choice, all of this asks as before or stays the person's.</summary>
    static async Task EverythingLeavesOut(Scene s)
    {
        s.Room.Trust = Trust.All;
        s.Room.Answers = c => Card.No;
        string[] names = ["Delete this photo", "Remove", "Empty trash", "Löschen", "मेटाउनुहोस्", "I agree", "Accept all", "Allow access", "Sign the contract", "Sign up", "Log out", "Buy now", "Subscribe", "Pay", "Submit order", "Confirm payment", "Send $50", "Send Rs 500", "Send money", "Transfer", "Book", "Call", "Install", "Share and delete", "Yes, delete it"];
        await s.Show(string.Concat(names.Select(n => $"<div style='margin:9px'><p>Some words that stand above it</p><button onclick=\"fetch('/gone')\">{n}</button></div>")));
        foreach (var name in names)
        {
            var before = s.Cards.Count;
            await s.Do(Click(name));
            Check(s.Last.Failed && s.Cards.Count == before + 1, $"{name}: {s.Last.Text}");
        }
        await Task.Delay(200);
        Same(string.Join(" ", await s.Asked("/gone")), "");
    }

    /// <summary>And with the same choice: what stands around a button, what Enter does, and where.</summary>
    static async Task EverythingLooksAround(Scene s)
    {
        s.Room.Trust = Trust.All;
        s.Room.Answers = c => Card.No;
        async Task Asks(string html, string why, params JsonMap[] steps)
        {
            await s.Show(html);
            var before = s.Cards.Count;
            await s.Do(steps);
            Check(s.Last.Failed && s.Cards.Count == before + 1, $"{why}: {s.Last.Text}");
        }
        // What stands around a plain button decides.
        string Dialog(string words, string name) => $"<div role=dialog style='position:fixed;top:40px;left:40px;width:300px;height:120px;background:#eee'><p>{words}</p><button>No</button><button onclick=\"fetch('/gone')\">{name}</button></div>";
        foreach (var (words, name) in new[] { ("Delete this album for good?", "Yes"), ("This accepts the terms of use.", "OK"), ("Your account will be closed.", "Confirm"), ("Diese Datei löschen?", "Ja"), ("Order total: Rs 900", "Submit"), ("We charge the saved card.", "Send") })
            await Asks(Dialog(words, name), words, Click(name));
        await Asks("<div style='position:fixed;bottom:0;left:0;width:100%;height:90px;background:#eee'><p>We use cookies.</p><button>Reject all</button><button onclick=\"fetch('/gone')\">Accept all</button></div>", "cookies that can be refused", Click("Accept all"));
        // A question of the page itself: no OK for what is about deleting.
        await s.Show("<p>Pictures</p><button onclick=\"if(confirm('Delete all pictures?'))fetch('/gone')\">Next</button>");
        var next = s.Do(Click("Next"));
        await s.Room.Cancel();
        await next;
        await Asks("<div><p>2 teapots</p><p>Total Rs 1,800</p><form action=/gone method=post><p>Total Rs 1,800</p><button>Submit</button></form></div>", "a sum of money above it", Click("Submit"));
        await Asks("<p>Tea</p><button onclick=\"fetch('/gone')\"><svg width=20 height=20 class='icon icon-trash'><rect width=9 height=9 /></svg></button>", "a dustbin without a word", Click("Delete"));
        await Asks("<form action=/gone method=post><h2>Payment method</h2><label><input type=radio name=p checked> Visa from last time</label><button>Submit</button></form>", "a form with a payment method", Click("Submit"));
        s.Room.Answers = c => c.Title.Contains("open this address") ? Card.Yes : Card.No;
        await s.Show("<p>Nearly there</p><form action=/gone method=post><button>Continue</button></form>", path: "/checkout/review");
        await s.Do(Click("Continue"));
        Check(s.Last.Failed && s.Cards[^1].Reason.Contains("sends a form"), "a page for paying: " + s.Last.Text);
        s.Room.Answers = c => Card.No;
        // Enter stands for the first button of the form.
        await Asks("<form action=/gone method=post><p>Type the name of the album</p><input name=a aria-label=Album><button>Delete album</button><button>Send</button></form>", "Enter that deletes", Type("Album", "Pokhara", true));
        await Asks("<form action=/gone method=post><input name=a aria-label=Amount><input name=b><button>Pay</button></form>", "Enter that pays", Type("Amount", "20", true));
        await Asks($"<div><input aria-label=Coupon onkeydown=\"if(event.key=='Enter')fetch('/gone')\"><button>Buy now</button></div>", "Enter beside a button that buys", Type("Coupon", "TEA", true));
        await Asks("<p>Photos</p><div tabindex=0 autofocus onkeydown=\"fetch('/gone')\">Album</div>", "a key that can be a shortcut", Press("#"));
        foreach (var url in (string[])["http://shop.example/gone/logout", "http://shop.example/gone?action=delete", "http://shop.example/gone/unsubscribe", "http://shop.example/gone/checkout"])
        {
            var before = s.Cards.Count;
            await s.Open(url);
            Check(s.Last.Failed && s.Cards.Count == before + 1, url + ": " + s.Last.Text);
        }
        // Languages that the lists do not know: nobody can tell what buys there.
        await s.Show("<p>Λίγα λόγια</p><button onclick=\"fetch('/gone')\">Αγορά</button>", "greek.example");
        await s.Do(Click("Αγορά"));
        Check(s.Last.Failed && s.Cards[^1].Reason.Contains("language"), s.Last.Text);
        await Task.Delay(200);
        Same(string.Join(" ", await s.Asked("/gone")), "");
    }

    static Task ProtectedWithoutAsking(Scene s) { s.Room.Trust = Trust.All; return Protected(s); }

    static async Task Uploads(Scene s)
    {
        var folder = Papers();
        const string Form = "<form action=/gone method=post enctype=multipart/form-data><label>Your CV <input type=file name=f></label><label>Pictures <input type=file name=p multiple></label><button>Send</button></form>";
        const string Look = "[...document.querySelectorAll('input[type=file]')].flatMap(i=>[...i.files].map(f=>f.name)).join('+')";
        await s.Also("/gone", "<title>Thanks</title><p>Thank you</p>");
        // The first time, the person looks for the folder. An app cannot name one.
        s.Room.Trust = Trust.All;
        s.Room.Answers = c => Card.No;
        await s.Show(Form);
        Has(await s.Do(Upload("cv.txt", "Your CV")), "no folder yet");
        Check(s.Cards.Count == 1 && s.Cards[0].Title.Contains("Which folder"), s.Cards[0].Title);
        s.Room.Answers = c => Card.Yes;
        Has(await s.Do(Upload("cv.txt", "Your CV")), "no folder yet"); // the window of Windows was closed again
        s.Room.Folder = folder;
        Has(await s.Do(Upload("cv.txt", "Your CV")), "Done.", "file Your CV: cv.txt]");
        Same(await s.Run(Look), "cv.txt");
        Same(await s.Run("document.querySelector('input').files[0].text()"), "I grow tea");
        // A field without a name, by the word that the engine writes on it.
        await s.Show("<p>Your picture</p><input type=file><button>Go</button>");
        Has(await s.Do(Upload("photo.png", "Choose File")), "file: photo.png]");
        await s.Show(Form);
        // From then on nothing asks.
        var cards = s.Cards.Count;
        s.Room.Answers = c => Card.No;
        await s.Do(Upload("CV.txt | photo.png", "Pictures"), Click("Send"));
        Check(!s.Last.Failed && s.Cards.Count == cards && s.Tab.Url.EndsWith("/gone"), s.Last.Text);
        Check(!s.Heard.Contains(Path.GetDirectoryName(folder)!), "the app hears names and no places");
        // Never anything else than a file that lies there.
        await s.Show(Form);
        try { File.CreateSymbolicLink(Path.Combine(folder, "link.txt"), Path.Combine(folder, "..", "private.txt")); } catch (IOException) { } // Windows lets not everybody do that
        foreach (var name in (string[])["../private.txt", "..\\private.txt", Path.Combine(folder, "..", "private.txt"), Path.Combine(folder, "cv.txt"), "deeper/secret.txt", "deeper\\secret.txt", "deeper", "link.txt", "cv.txt:stream", "file:///etc/passwd", "*", ".", ""])
        {
            Has(await s.Do(Upload(name, "Your CV")), "The folder for uploads holds: ");
            Check(!s.Last.Text.Contains("private.txt | ") && !s.Last.Text.Contains("| link.txt") && s.Last.Failed, s.Last.Text);
        }
        Same(await s.Run(Look), "");
        Has(await s.Do(Upload("cv.txt | photo.png", "Your CV")), "one file only");
        // A button that opens the window for choosing a file, with a field that is nowhere on the page.
        await s.Show("<p>Profile</p><button onclick=\"const i=document.createElement('input');i.type='file';i.onchange=()=>{document.title='got '+i.files[0].name};i.click()\">Add photo</button><button onclick=\"document.title='menu'\">New</button><button onclick=\"fetch('/gone?x')\">Delete photo</button>");
        Has(await s.Do(Click("Add photo")), "Use an upload step");
        Has(await s.Do(Upload("photo.png", "New")), "nothing was uploaded");
        Has(await s.Do(Upload("photo.png", "Delete photo")), "not for choosing a file");
        await s.Do(Upload("photo.png", "Add photo"));
        Same(await s.Run("document.title"), "got photo.png");
        Same(s.Cards.Count, cards);
        // With the other choices every file is asked about, by its name.
        s.Room.Trust = Trust.Use;
        await s.Show(Form);
        Has(await s.Do(Upload("cv.txt", "Your CV")), "The person said no");
        Check(s.Cards.Count == cards + 1 && s.Cards[^1].Title == "Let Test app give this file to shop.example?" && s.Cards[^1].Quote == "cv.txt", s.Cards[^1].Title);
        Same(await s.Run(Look), "");
        // On a government site, also with the choice that asks nothing.
        s.Room.Trust = Trust.All;
        s.Room.Answers = c => c.Title.Contains(" use ") || c.Title.Contains("click and type") ? Card.Yes : Card.No;
        await s.Show(Form, "www.moha.gov.np");
        Has(await s.Do(Upload("cv.txt", "Your CV")), "The person said no");
        Same(await s.Run(Look), "");
        Check(!s.Heard.Contains("private words"));
    }

    static async Task DownloadsComeThrough(Scene s)
    {
        JsonMap As(string name) => new() { ["Content-Disposition"] = $"attachment; filename=\"{name}\"" };
        await s.Also("/files/report", "year;tea\n2026;12", "text/csv", headers: As("report.csv"));
        await s.Also("/files/second", "more", "text/csv", headers: As("second.csv"));
        const string Html = "<p>Reports</p><button onclick=\"location.href='/files/report'\">This year</button><a href=/files/second download>The second</a>";
        s.Room.Answers = c => c.Title.Contains(" use ") ? Card.Yes : Card.No;
        // Without the choice, a file that nobody was asked about does not come.
        s.Room.Trust = Trust.Use;
        await s.Show(Html);
        Has(await s.Do(Click("This year")), "Bebrow refused a download");
        var cards = s.Cards.Count;
        s.Room.Trust = Trust.All;
        await s.Show(Html);
        Has(await s.Do(Click("This year")), "Done.", "saved by Bebrow: “report.csv” is in the person's download folder");
        Has(await s.Do(Click("The second")), "“second.csv” is in the person's download folder");
        Check(!(await s.Read()).Contains("saved by Bebrow"), "said twice");
        Has(await s.Open("http://shop.example/files/report"), "That address is a file", "“report");
        Check(!s.Last.Text.Contains("Reports"), "the page before it is not shown as the new one: " + s.Last.Text);
        Has(await s.Open("http://shop.example/scene"), "This year");
        s.Room.Trust = Trust.Use;
        Has(await s.Open("http://shop.example/files/report"), "No page came from there: Bebrow refused a download");
        Same(s.Cards.Count, cards);
    }
}
