using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Winnow;

/// One thing the AI can do. Says is what it's told, and %1 in there stands for the words that go with it. Heat is how freely it may choose its words: low for fixing, higher for ideas.
sealed record AiJob(string Does, string Title, string Glyph, string Says, string Try)
{
    public double Heat { get; init; } = 0.5;
    public bool Pastes { get; init; }        // the answer takes the place of the text
    public bool NoText { get; init; }        // it's only about the words typed with it
    public int Least { get; init; }          // letters of text it takes to be worth it
    public string Ask { get; init; } = "";   // what to type with it, when it needs that
    public string[] Eg { get; init; } = [];
    public string Words { get; init; } = ""; // other ways people think of it
    public string About { get; init; } = "";
}

/// Everything the AI does with text, in one place.
static class AiJobs
{
    const string Only = " Answer with only the new text.", Same = " Keep the language it's written in, and every name, number and date.";

    public static readonly AiJob[] All =
    [
        new("fix", "Fix the writing", Glyphs.Check, "Fix the spelling, grammar and punctuation of this text. Keep its words, tone, language and line breaks where they're fine already. Answer with only the fixed text.", "fix this")
            { Heat = 0.1, Pastes = true, Words = "spelling grammar correct proofread typos punctuation", About = "Fixes spelling, grammar and punctuation, and leaves the rest alone. It shows which words changed." },
        new("short", "Make it shorter", Glyphs.Caret, "Make this text shorter and clearer. Keep the meaning, the tone, the language, and every name, number and date. Answer with only the new text.", "shorten this")
            { Heat = 0.3, Pastes = true, Least = 160, Words = "shorten trim cut concise", About = "Says the same in fewer words." },
        new("clear", "Make it clearer", Glyphs.Bulb, "Rewrite this text so it's easier to understand. Use plain words and short sentences, and keep everything it says." + Same + Only, "make this clearer")
            { Heat = 0.3, Pastes = true, Words = "clear simplify plain readable rewrite improve", About = "Plain words and shorter sentences, with everything still in it." },
        new("long", "Make it longer", Glyphs.Rows, "Write this text out a little more, about half as long again. Only say more about what's already there, and make nothing up." + Same + Only, "say more")
            { Heat = 0.3, Pastes = true, Words = "expand longer elaborate more", About = "Writes it out a little more." },
        new("tone", "Change the tone", Glyphs.Smile, "Rewrite this text so it sounds %1. Also the greeting and the ending, if there are any. Keep the meaning and about the same length, and write no comments on it." + Same + Only, "make this friendlier")
            { Heat = 0.4, Pastes = true, Ask = "Friendlier, more formal, firmer", Eg = ["friendlier", "more formal", "firmer", "more casual"], Words = "friendly friendlier formal firm polite professional casual tone", About = "Makes it friendlier, more formal, firmer, or anything you type." },
        new("write", "Turn points into text", Glyphs.Pencil, "Turn these notes into flowing text, in full sentences. Use everything in them and nothing else." + Same + Only, "write this out")
            { Heat = 0.4, Pastes = true, Words = "notes points draft paragraph prose email write out", About = "Makes full sentences out of short notes." },
        new("list", "Turn it into a list", Glyphs.Rows, "Turn this text into a list, one point on each line, each starting with a dash. Keep the order, and leave nothing out that matters." + Same + " Answer with only the list.", "make this a list")
            { Heat = 0.2, Pastes = true, Words = "bullets bullet points dashes", About = "One point on each line." },
        new("title", "Write a title", Glyphs.Letter, "Write three short titles for this text, in its language, each on a line of its own starting with a dash. Each has at most eight words, and says what it's about without exaggerating. Answer with only those.", "title for this")
            { Heat = 0.8, Words = "subject line headline name heading", About = "Three titles or subject lines to choose from." },
        new("way", "Change it your way", Glyphs.Spark, "Rewrite this text like this: %1. Keep the meaning." + Same + Only, "rewrite this as a text message")
            { Heat = 0.5, Pastes = true, Ask = "How should it be?", Eg = ["as a text message", "for a ten-year-old", "without jargon"], Words = "rewrite custom rephrase", About = "Rewrites it the way you describe." },

        new("sum", "Sum it up", Glyphs.Rows, "Sum up this text in a few short sentences, in the language it's written in. Keep names, numbers and dates as they are.", "sum this up")
            { Heat = 0.3, Least = 160, Words = "summary summarize tldr gist", About = "The gist, in a few sentences." },
        new("points", "Key points", Glyphs.Marker, "List the most important points of this text, three to six and no more, each on a line of its own starting with a dash. Keep each to one short sentence." + Same + " Answer with only the list.", "key points")
            { Heat = 0.3, Least = 160, Words = "main takeaways bullets summary important", About = "The most important points, six at most." },
        new("explain", "Explain it", Glyphs.Bulb, "Explain this in simple words, in a few sentences.", "explain this")
            { Words = "meaning what does mean simple understand", About = "Says it in simple words." },
        new("about", "Ask about this text", Glyphs.Chat, "Answer this question using only the text below: %1\nIf the text doesn't say, answer that it doesn't, and don't guess.", "ask about this when is it due")
            { Heat = 0.3, Ask = "What do you want to know?", Eg = ["when is it due", "who has to do what"], Words = "question find in text document", About = "Answers a question from the text, and says so when it isn't in there." },
        new("want", "What do they want?", Glyphs.Info, "Say what the person who wrote this wants from the reader, in one or two short sentences. Then list what the reader has to do or answer, each on a line of its own starting with a dash. If they don't ask for anything, say that. Stick to what the text says.", "what are they asking")
            { Heat = 0.3, Words = "asking request email message need action", About = "What a message asks of you, and what you'd have to do." },
        new("todos", "Find the to-dos", Glyphs.Check, "List everything in this text that somebody has to do, each on a line of its own starting with a dash and a verb. Say who and by when, if the text does. Don't add any. If nobody has to do anything, answer only: Nothing to do." , "to-dos in this")
            { Heat = 0.2, Words = "todo tasks action items todos", About = "Lists what has to be done. Each can become a note, a reminder or a Todoist task." },
        new("dates", "Find dates and names", Glyphs.Clock, "List the dates, times, people, places, phone numbers and addresses in this text, each on a line of its own starting with a dash, with a few words on what it is. Copy them exactly. If there are none, answer only: None in there.", "dates in this")
            { Heat = 0.1, Words = "dates names people phone addresses extract contacts when who", About = "Pulls out dates, people, places and numbers." },

        new("reply", "Draft a reply", Glyphs.Out, "Write a reply to this message, for the person who got it to send. Keep it short, natural and friendly, in the language of the message. Don't make up facts, names, times or reasons: if the reply can't do without one you don't know, put a word for it in square brackets, and otherwise use no brackets at all. Answer with only the reply, without a subject line.", "reply to this")
            { Heat = 0.6, Pastes = true, Words = "answer respond email message write back", About = "Writes a reply. You choose what it should say first." },

        new("code", "Explain or fix code", Glyphs.Code, "Look at this code. Say in one or two sentences what it does. Then name anything that's wrong with it, and show only the lines to change. If nothing is wrong, say so. Don't invent problems.", "what's wrong with this code")
            { Heat = 0.2, Words = "code bug error debug program script", About = "Says what the code does and what's wrong with it." },
        new("command", "Write a command", Glyphs.Code, "Write a command for Windows PowerShell that does this: %1\nAnswer with only the command on the first lines, then an empty line, then one short sentence on what it does. If it deletes or overwrites something, say that first in that sentence.", "powershell to list the largest files here")
            { Heat = 0.2, NoText = true, Ask = "What should it do?", Eg = ["list the ten largest files here", "rename all photos to their date"], Words = "powershell terminal shell cmd script", About = "Writes a PowerShell command and says what it does. Winnow never runs it." },
        new("formula", "Write a formula", Glyphs.Calc, "Write one Excel formula that does this: %1\nAnswer with only the formula on the first line, then an empty line, then one short sentence on which cells it expects.", "excel formula for the average of the last 7 days")
            { Heat = 0.2, NoText = true, Ask = "What should it work out?", Eg = ["add up B where A says Paid", "the average of the last 7 rows"], Words = "excel google sheets spreadsheet function", About = "Writes a formula for Excel or Google Sheets." }
    ];

    public static AiJob Of(string does) => All.First(j => j.Does == does);
    public static AiJob? Called(string title) => All.FirstOrDefault(j => j.Title == title);

    /// What it's told, with your words and the text in it.
    public static string Tell(string says, string words, string text) => says.Replace("%1", words.Trim().TrimEnd('.')) + (text == "" ? "" : "\n\nThe text:\n\n" + text + (says.StartsWith("Answer this question") ? "\n\nThe question: " + words.Trim() : "")); // the small models forget a question that's only before a long text

    const string This = @"(?:this|it|this text|this message|this email|(?:the )?(?:text|thing) i(?: just)? (?:copied|selected)|what(?: i|'s| is)?(?: just| have)? (?:copied|selected|on my clipboard|on the clipboard)|(?:my |the )?clipboard)";
    static readonly (string does, string pattern)[] ways =
    [
        ("code", $@"(?:what(?:'s|s| is) wrong with|fix|debug|explain|check|look at) (?:this|my|the) (?:code|script|function)|what does this (?:code|script|function) do"),
        ("sum", $@"(?:sum up|summari[sz]e|give me (?:a |the )?(?:summary|gist) of) {This}|sum {This} up|(?:a |the )?(?:summary|gist|tl;?dr)(?: of this)?"),
        ("fix", $@"(?:fix|correct|proofread|spell ?check)(?: the (?:spelling|grammar|writing|typos)(?: (?:of|in))?)? {This}"),
        ("short", $@"(?:shorten|trim) {This}|make {This} (?:shorter|more concise)"),
        ("clear", $@"make {This} (?:clearer|easier to (?:read|understand)|simpler)|simplify {This}"),
        ("long", $@"(?:say more|expand {This}|make {This} longer|elaborate(?: on {This})?)"),
        ("way", $@"(?:rewrite|rephrase|reword|redo) {This} (?<w>(?:as|for|in|so|like|without|with|to) .+)"),
        ("tone", $@"make {This} (?:sound )?(?<w>(?:(?:more|less) )?(?:friendl(?:y|ier)|formal|informal|casual|firm(?:er)?|polite(?:r)?|professional|warm(?:er)?|confident|kind(?:er)?|neutral|serious|excited))|(?<w>friendlier|firmer|politer|warmer|kinder|(?:more|less) (?:formal|casual|polite|professional|friendly|confident))"),
        ("write", $@"write {This} out|turn {This} into (?:text|sentences|prose|paragraphs|a paragraph)"),
        ("list", $@"(?:make|turn) {This}(?: into)? (?:a (?:bulleted )?list|bullets|bullet points)"),
        ("title", $@"(?:a |some )?(?:titles?|headlines?) for {This}|(?:an? )?(?:email )?subject line(?: for {This})?"),
        ("points", $@"(?:the )?(?:key|main|important) (?:points|takeaways)(?: (?:of|in|from) {This})?"),
        ("explain", $@"explain {This}|what does this mean"),
        ("about", $@"ask about {This}[,:]? (?<w>.+)"),
        ("want", @"what (?:are they|is (?:he|she)|do they|does (?:he|she)) (?:asking|want)(?: (?:for|me to do|from me))?"),
        ("todos", $@"(?:find |list )?(?:the )?(?:to-?dos|tasks|action items)(?: (?:in|from) {This})"),
        ("dates", $@"(?:find |list )?(?:the )?(?:dates|names|dates and names|phone numbers|people)(?: (?:in|from) {This})"),
        ("reply", $@"(?:reply to|answer|draft (?:a )?(?:reply|answer) to|write (?:a )?(?:reply|answer) to|respond to) {This}"),
        ("command", @"(?:(?:a )?(?:powershell|terminal|command line)(?: command| script)?) (?:to|for|that) (?<w>.+)"),
        ("formula", @"(?:an? )?(?:excel|google sheets|sheets|spreadsheet) formula (?:for|to|that) (?<w>.+)")
    ];

    /// "ai why is the sky blue", or something with your text: "fix this", "make this friendlier", "sum up what i copied".
    public static (string does, string words)? Read(string text)
    {
        text = text.Trim();
        if (text.Length < 5 || text.Length > 400) return null;
        if (Regex.Match(text, @"^(?:ai|ask (?:the )?(?:local )?ai|local ai)[,:]?\s+(?!on this pc$|chat$|commands?$|model)(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } a) return ("ask", a.Groups[1].Value.Trim());
        string q = Regex.Replace(text.TrimEnd('?', '.', '!').Replace('’', '\''), @"\s+", " ");
        foreach (var (does, p) in ways)
            if (Regex.Match(q, $"^(?:please |can you |could you )?(?:{p})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } m) return (does, m.Groups["w"].Value.Trim());
        return null;
    }

    /// Ideas want more freedom than facts.
    public static double HeatOf(string question) => Regex.IsMatch(question, @"\b(?:ideas?|names? for|brainstorm|suggest|suggestions|poem|story|joke|slogan|creative|funny|invent|imagine)\b", RegexOptions.IgnoreCase) ? 0.9 : 0.5;

    // ---------- what changed ----------
    /// The words that are different, as what was there and what's there now. Empty for one of the two means it was added or left out.
    public static List<(string was, string now)> Changed(string old, string fresh)
    {
        static string[] Bits(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var (a, b) = (Bits(old), Bits(fresh));
        var res = new List<(string, string)>();
        if (a.Length * (long)b.Length > 9_000_000) return res;
        var same = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--) for (int j = b.Length - 1; j >= 0; j--) same[i, j] = a[i] == b[j] ? same[i + 1, j + 1] + 1 : Math.Max(same[i + 1, j], same[i, j + 1]);
        var (was, now) = (new List<string>(), new List<string>());
        void Keep() { if (was.Count == now.Count) res.AddRange(was.Zip(now)); else if (was.Count + now.Count > 0) res.Add((string.Join(" ", was), string.Join(" ", now))); was.Clear(); now.Clear(); }
        int x = 0, y = 0;
        while (x < a.Length || y < b.Length)
            if (x < a.Length && y < b.Length && a[x] == b[y]) { Keep(); x++; y++; }
            else if (y >= b.Length || x < a.Length && same[x + 1, y] >= same[x, y + 1]) was.Add(a[x++]);
            else now.Add(b[y++]);
        Keep();
        return res;
    }

    /// The points of an answer that is a list, without their dashes.
    public static List<string> Points(string answer) => [.. answer.Split('\n').Select(l => l.Trim()).Where(l => Regex.IsMatch(l, @"^(?:[-•*]|\d+[.)])\s+\S")).Select(l => Regex.Replace(l, @"^(?:[-•*]|\d+[.)])\s+(?:\[.?\]\s*)?", ""))];
}
