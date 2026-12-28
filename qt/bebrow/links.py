"""Links without the marks that say who clicked where. The same names as in the Windows version."""

from __future__ import annotations

from urllib.parse import urlsplit

from bebrow.urls import site_of

# Only names that are used for nothing but following people. A name that some shop uses for its goods is not here.
MARKS = frozenset(
    "fbclid gclid gclsrc dclid gbraid wbraid msclkid yclid ysclid twclid ttclid li_fat_id igshid igsh mc_cid mc_eid mkt_tok "
    "oly_anon_id oly_enc_id vero_id vero_conv _hsenc _hsmi __hssc __hstc __hsfp hsctatracking rb_clickid s_cid wickedid irclickid "
    "epik srsltid _openstat guccounter guce_referrer guce_referrer_sig ml_subscriber ml_subscriber_hash sc_campaign sc_channel "
    "sc_content sc_medium sc_outcome sc_geo sc_country at_campaign at_medium ns_source ns_mchannel ns_campaign ns_linkname ns_fee".split()
)
STARTS = ("utm_", "mtm_", "pk_")
# On these sites a short name means the same.
HERE = {
    "youtube.com": "si pp feature", "youtu.be": "si feature", "spotify.com": "si", "twitter.com": "s t ref_src", "x.com": "s t ref_src",
    "reddit.com": "share_id rdt", "tiktok.com": "_r _t is_from_webapp sender_device",
    "amazon.com": "ref ref_ pd_rd_i pd_rd_r pd_rd_w pd_rd_wg pf_rd_i pf_rd_m pf_rd_p pf_rd_r pf_rd_s pf_rd_t qid sr sprefix crid dib dib_tag",
}  # fmt: skip


def clean(url: str) -> str:
    """The same address without them. Everything else stays letter for letter."""
    front, mark, rest = url.partition("?")
    if not mark or not url.lower().startswith("http"):
        return url
    query, hash_, end = rest.partition("#")
    here = HERE.get(site_of(urlsplit(url).hostname or ""), "").split()

    def follows(part: str) -> bool:
        name = part.split("=")[0]
        return name.lower() in MARKS or name.lower().startswith(STARTS) or name in here

    kept = "&".join(p for p in query.split("&") if not follows(p))
    return front + ("?" + kept if kept else "") + hash_ + end
