using System.Text;

namespace Bebrow;

/// <summary>Style rules for people who want pages easier to read or to follow. Empty while nothing is switched on, so that
/// pages cost no more than before.</summary>
public static class Reading
{
    // Signs drawn with letters of a special font would turn into boxes or words.
    const string Text = "body :not(svg,svg *,i,code,pre,kbd,samp,code *,pre *,math,math *,[class*=icon i],[class*=symbol i],[class^=fa-],[class*=' fa-'],[class*=glyph i],[aria-hidden=true])";

    public static string Css(Settings s)
    {
        var css = new StringBuilder();
        if (s.Text("page_font") is { Length: > 0 } font) css.Append($"body,{Text}{{font-family:\"{font}\",sans-serif!important}}\n");
        // The distances that the accessibility guidelines (WCAG 1.4.12) ask pages to bear.
        if (s.On("text_spacing")) css.Append($"{Text}{{line-height:1.6!important;letter-spacing:.12em!important;word-spacing:.16em!important}}\np{{margin-bottom:2em!important}}\n");
        // Two colours, so that one of them stands out on any ground.
        if (s.On("focus_highlight")) css.Append(":focus-visible{outline:3px solid #ffbf47!important;outline-offset:2px!important;box-shadow:0 0 0 2px #1b1b1b,0 0 0 7px #1b1b1b!important}\n");
        if (s.On("underline_links")) css.Append("a[href]:not(:has(img,svg,picture)){text-decoration:underline!important;text-underline-offset:.15em}\n");
        if (s.On("less_motion")) css.Append("*,*::before,*::after{animation-duration:.001ms!important;animation-delay:0s!important;animation-iteration-count:1!important;transition-duration:.001ms!important;transition-delay:0s!important;scroll-behavior:auto!important}\n");
        return css.ToString();
    }

    public static readonly string[] Names = ["page_font", "text_spacing", "focus_highlight", "underline_links", "less_motion"];
}
