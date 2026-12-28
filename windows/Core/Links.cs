namespace Bebrow;

/// <summary>Links without the marks that say who clicked where.</summary>
public static class CleanLink
{
    // Only names that are used for nothing but following people. A name that some shop uses for its goods is not here.
    static readonly HashSet<string> Marks = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "gclsrc", "dclid", "gbraid", "wbraid", "msclkid", "yclid", "ysclid", "twclid", "ttclid", "li_fat_id", "igshid", "igsh", "mc_cid", "mc_eid", "mkt_tok", "oly_anon_id", "oly_enc_id",
        "vero_id", "vero_conv", "_hsenc", "_hsmi", "__hssc", "__hstc", "__hsfp", "hsctatracking", "rb_clickid", "s_cid", "wickedid", "irclickid", "epik", "srsltid", "_openstat", "guccounter", "guce_referrer", "guce_referrer_sig",
        "ml_subscriber", "ml_subscriber_hash", "sc_campaign", "sc_channel", "sc_content", "sc_medium", "sc_outcome", "sc_geo", "sc_country", "at_campaign", "at_medium", "ns_source", "ns_mchannel", "ns_campaign", "ns_linkname", "ns_fee",
    };

    // On these sites a short name means the same.
    static readonly Dictionary<string, string[]> Here = new()
    {
        ["youtube.com"] = ["si", "pp", "feature"], ["youtu.be"] = ["si", "feature"], ["spotify.com"] = ["si"], ["twitter.com"] = ["s", "t", "ref_src"], ["x.com"] = ["s", "t", "ref_src"], ["reddit.com"] = ["share_id", "rdt"],
        ["amazon.com"] = ["ref", "ref_", "pd_rd_i", "pd_rd_r", "pd_rd_w", "pd_rd_wg", "pf_rd_i", "pf_rd_m", "pf_rd_p", "pf_rd_r", "pf_rd_s", "pf_rd_t", "qid", "sr", "sprefix", "crid", "dib", "dib_tag"], ["tiktok.com"] = ["_r", "_t", "is_from_webapp", "sender_device"],
    };

    /// <summary>The same address without them. Everything else stays letter for letter.</summary>
    public static string Of(string url)
    {
        var q = url.IndexOf('?');
        if (q < 0 || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return url;
        var hash = url.IndexOf('#', q);
        var end = hash < 0 ? url.Length : hash;
        var here = Here.GetValueOrDefault(Blocker.Site(Address.Host(url))) ?? [];
        var kept = url[(q + 1)..end].Split('&').Where(p =>
        {
            var name = p.Split('=')[0];
            return !(Marks.Contains(name) || name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("mtm_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("pk_", StringComparison.OrdinalIgnoreCase) || here.Contains(name));
        }).ToList();
        var rest = string.Join('&', kept);
        return url[..q] + (rest.Length > 0 ? "?" + rest : "") + url[end..];
    }
}
