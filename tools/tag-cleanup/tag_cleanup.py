#!/usr/bin/env python3
"""Builds the proposed tag clean-up mapping from an export of image tags.

Usage: tag_cleanup.py <images.json>

Input: a JSON array of images with at least Tags (or TagsCsv, in exports from before the migration), exported with tools/cosmos-query.py, e.g.
  ~/.venvs/cosmos/bin/python tools/cosmos-query.py prod --container Images \
      "SELECT i.Name, i.Caption, i.Tags, i.GalleryId FROM i" > images.json
Output:
  - tag-cleanup-mapping.csv next to this script: one row per existing tag. The migration job reads it.
  - LB.PhotoGalleries.Shared/TagAliases.json: old tag name -> current tag(s), used by the site when tags are added
    and to redirect old tag URLs.
  - a summary on stdout.
Nothing is written to Cosmos.

Each rule has a decision id so a rejected decision can be switched off in DECISIONS.
"""
import collections
import csv
import json
import os
import re
import sys

ALIASES_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "LB.PhotoGalleries.Shared",
                            "TagAliases.json")

# Decisions, as approved on 2026-12-21. False switches a rule off.
DECISIONS = {
    "D1-format-variants": True,   # merge spacing/punctuation/plural variants into the most-used form
    "D2-misspellings": True,      # merge curated misspellings into the correct spelling
    "D3-synonyms": True,          # merge curated synonyms (bsb = british superbikes, ...)
    "D4-years-months": True,      # drop year and month tags (taken date covers them)
    "D5-round-numbers": False,    # rejected 2026-12-21. Would drop "round 4", "rd2", "race 1": meaningless without series and year
    "D6-race-numbers": False,     # rejected 2026-12-21. Would drop bare numbers, keeping bike models such as 675 or 1198
    "D7-number-prefix": True,     # "33 tommy hill" -> "tommy hill"; "bsb 2014" -> "bsb"
    "D8-generic": True,           # drop words that fit every photo on the site (motorcycles, racing, england)
    "D9-junk": True,              # drop template leftovers and punctuation ("=", "general tags (optional)")
    "D10-long-tags": True,        # split whole titles saved as one tag into known tags
    "D11-compounds": True,        # "thruxton bsb" -> "thruxton" + "bsb" when both are well-used tags
}

TITLE_LIKE = re.compile(r"(19|20)\d\d|\b(round|rd)\s*\d|^\d+\s|=|(\S+\s+){7}")

INNER_NUMBER = re.compile(r"[\d\s]+|(round|rd|race)\s*\d+")

# First words of tags whose trailing number is part of the tag, not a race number.
NOT_A_NAME = {"round", "rd", "race", "lap", "turn", "gear", "number", "class", "concept", "ce"}

MAKES = {"honda", "yamaha", "kawasaki", "suzuki", "ducati", "bmw", "aprilia", "triumph", "ktm", "mv agusta",
         "harley-davidson", "husqvarna", "norton", "moto guzzi", "benelli", "royal enfield", "buell"}

# Phrases that read as one thing and must not be split.
NO_SPLIT = {"grid girls", "grid girl", "brolly girls", "monster girl", "pit walk", "pitlane walk",
            "safety car", "race fans", "bike meet", "pillion ride", "pillion rides"}

MONTHS = set("january february march april may june july august september october november december "
             "jan feb mar apr jun jul aug sep sept oct nov dec septemeber".split())

# Bike models, engine sizes and classes that look like race numbers but aren't.
KEEP_NUMBERS = {"125", "500", "600", "675", "748", "749", "851", "888", "899", "916", "990", "996", "999",
                "1000", "1098", "1190", "1198", "1199", "1290"}

# Short tags that are real (GSX-R generations, models, venues).
KEEP_SHORT = {"k1", "k3", "k4", "k5", "k8", "k9", "rc", "v2", "f2", "f4", "sx", "ev", "tv", "tj", "pj", "oe",
              "jx", "mv", "gp", "mo", "wk", "2d", "p6"}

# Kept as they are even though a rule would otherwise change them.
KEEP_AS_IS = {"superbikes",  # can mean World Superbikes, the series: not merged into "superbike"
              "777 rr motorsport", "690 smc r", "450 smr", "1 piece suit", "this is england 1986",
              "1198s", "999s", "748s", "749s", "brooke", "brookes", "smith", "smiths", "sunny", "sunnies",
              "wet", "wets", "africa twin adventure sports", "category a", "category b", "august",
              "augusta", "race truck", "photographs", "mar racing", "air racing", "amr racing", "mnr racing",
              "gns racing", "gse racing", "aim racing", "dao racing", "dat racing", "jhs racing",
              "jmh racing", "ap kawasaki", "pr kawasaki", "pr racing kawasaki", "np racing kawasaki",
              "air racing kawasaki", "astro racing kawasaki", "dao racing kawasaki", "sabrina", "sarina",
              "wheels", "celebrating", "brooks", "colin appleyard macadam racing"}

JUNK = {"=", "/", "?", "[3", "]", "general tags (optional)", "1 bsb champ 2008", "unknown", "unknow",
        "= 2013", "champ", "think", "camera"}

GENERIC = {"motorcycles", "motorcycle", "motorbikes", "motorbike", "bikes", "bike", "racing", "race track",
           "track", "championship", "british", "england", "united kingdom", "uk", "gb"}

MISSPELLINGS = {
    "kawaski": "kawasaki", "kawasaski": "kawasaki", "kawsaki": "kawasaki",
    "nallory park": "mallory park", "geralink kawasaki": "gearlink kawasaki",
    "ruichi kiyonari": "ryuichi kiyonari", "ryuichi kyonari": "ryuichi kiyonari",
    "8 ruichi kiyonari": "ryuichi kiyonari",
    "mss colchaster kawasaki": "mss colchester kawasaki", "sparkey": "sparky",
    "press converence": "press conference", "pre-event press conferemce": "pre-event press conference",
    "alistair seeley": "alastair seeley", "34 alistair seeley": "alastair seeley", "glen irwin": "glenn irwin",
    "marshalls": "marshals", "marshall": "marshals", "marshal": "marshals",
    "racesafe marshall": "racesafe marshals", "racesafe marshalls": "racesafe marshals",
    "macams yamaha": "mcams yamaha", "leon maslam": "leon haslam", "leon haslem": "leon haslam",
    "john kirkham": "jon kirkham", "greame gowland": "graeme gowland", "mv augusta": "mv agusta",
    "leon xamier": "leon camier", "worz cescent suzuki": "worx crescent suzuki",
    "splitliath motorsport aprilia": "splitlath motorsport aprilia", "pirrelli": "pirelli",
    "crissy rouse": "chrissy rouse", "allan jon venter": "allann jon venter",
    "allann-jon venter": "allann jon venter", "allan john ventor": "allann jon venter",
    "aj": "allann jon venter", "photgrapher": "photographers", "pauli pekkanenn": "pauli pekkanen",
    "spectatotors": "spectators", "cacrbon fiber": "carbon fiber", "jack valentinel": "jack valentine",
    "alitali aprilia": "alitalia aprilia", "john mcguiness": "john mcguinness", "bbicycles": "bicycles",
    "an hutchinson": "ian hutchinson", "leceister square": "leicester square",
    "bmw motoradd motorsport": "bmw motorrad motorsport", "patrick muff": "patric muff",
    "centurian racing": "centurion racing", "map centurian triumph racing": "map centurion triumph racing",
    "brolley girl": "brolly girls", "james edmeads": "james edmeades", "jakob smrz": "jakub smrz",
    "bjorn estement": "bjorn estment", "noryuki haga": "noriyuki haga", "catrol honda": "castrol honda",
    "castol honda": "castrol honda", "andrew pit": "andrew pitt", "maz biaggi": "max biaggi",
    "joshua brookes": "josh brookes", "joshua caygill": "josh caygill", "atushi watanabe": "atsushi watanabe",
    "patrick mcdougal": "patrick mcdougall", "collin appleyard": "colin appleyard",
    "badley perie": "bradley perie", "jody lee davies": "jodi lee davies", "jodie lee davies": "jodi lee davies",
    "havier beltram": "havier beltran", "philt jessopp": "phil jessopp", "james hayden": "james haydon",
    "connor cummins": "conor cummins", "jonothan rea": "jonathan rea", "tdam blacklock": "adam blacklock",
    "tre wall": "tyre wall", "gr motosport": "gr motorsport", "elbown down": "elbow down",
    "chincane": "chicane", "andrew harbon": "andrew harbron",
    "jesse traylor": "jesse trayler", "jess trayler": "jesse trayler", "jess traylor": "jesse trayler",
    "jamie whitham": "james whitham", "james witham": "james whitham", "jamie witham": "james whitham", "fuchs-silkolene": "fuchs silkolene", "wheelys": "wheelies", "wheely": "wheelies",
    "jonny rea": "jonathan rea", "johnny rea": "jonathan rea", "karl mugeridge": "karl muggeridge",
    "nick saunders": "nick sanders", "nial mackenzie": "niall mackenzie",
    "shane bryne": "shane byrne", "chris vermuelen": "chris vermeulen", "tris palmer": "tristan palmer",
    "johnny rae": "jonathan rea", "rubens xaus": "ruben xaus", "micheal rutter": "michael rutter",
    "jen tinmouth": "jenny tinmouth",
}

# Unsure which spelling is right: left alone and listed for the owner to check.
NEEDS_CHECK = []

# Synonyms: one tag stands for several names. A list means the tag splits into several.
SYNONYMS = {
    "british superbikes": "bsb", "british superbike": "bsb", "british super bike": "bsb",
    "british superbike championship": "bsb",
    "british supersport": "bss", "british supersport championship": "bss",
    "world superbikes": "sbk", "world superbike": "sbk", "wsb": "sbk", "wsbk": "sbk",
    "mce": "mce insurance",
    "mce british superbikes": ["mce insurance", "bsb"], "mce bsb": ["mce insurance", "bsb"],
    "mce insurance bsb": ["mce insurance", "bsb"],
    "lb": "londonbikers", "lb.com": "londonbikers", "london bikers": "londonbikers",
    "londonbikers.com": "londonbikers",
    "north west 200": "nw200", "nw 200": "nw200",
    "tt": "iom tt", "isle of man tt": "iom tt", "tourist trophy": "iom tt", "iomtt": "iom tt",
    "o2": "the o2",
}


def norm(tag):
    return re.sub(r"\s+", " ", tag.strip().lower())


def tags_of(image):
    # Tags is a list since the tag migration; exports from before it have the TagsCsv string instead
    raw = image.get("Tags") or (image.get("TagsCsv") or "").split(",")
    return {norm(t) for t in raw if norm(t)}


def singular(word):
    if len(word) > 4 and word.endswith("ies"):
        return word[:-3] + "y"
    if len(word) > 3 and word.endswith("es") and word[-3] in "sxz":
        return word[:-2]
    if len(word) > 3 and word.endswith("s") and not word.endswith("ss"):
        return word[:-1]
    return word


def format_key(tag):
    tag = tag.replace("'s", "").replace("’s", "")
    return re.sub(r"[\s\-_.'’&/]+", "", " ".join(singular(w) for w in tag.split()))


def build(freq):
    # D1: the most-used form of each spacing/punctuation/plural group wins
    groups = collections.defaultdict(list)
    for t in freq:
        if t not in KEEP_AS_IS:
            groups[format_key(t)].append(t)
    canonical_form = {}
    for members in groups.values():
        if len(members) > 1:
            best = max(members, key=lambda m: (freq[m], -len(m)))
            for m in members:
                if m != best:
                    canonical_form[m] = best

    def step(t):
        """One rewrite of a tag: (new tags, rule) or None when nothing applies."""
        on = DECISIONS
        if t in KEEP_AS_IS:
            return None
        if on["D9-junk"] and (t in JUNK or not re.search(r"[a-z0-9]", t)):
            return [], "D9-junk"
        if on["D2-misspellings"] and t in MISSPELLINGS:
            return [MISSPELLINGS[t]], "D2-misspellings"
        if on["D3-synonyms"] and t in SYNONYMS:
            v = SYNONYMS[t]
            return (v if isinstance(v, list) else [v]), "D3-synonyms"
        if on["D4-years-months"] and (t in MONTHS or re.fullmatch(r"(19|20)\d\d", t)):
            return [], "D4-years-months"
        if on["D5-round-numbers"] and re.fullmatch(r"(round|rd|race)\s*\d+", t):
            return [], "D5-round-numbers"
        if on["D6-race-numbers"] and re.fullmatch(r"[\d\s]+", t) and t not in KEEP_NUMBERS:
            return [], "D6-race-numbers"
        if on["D8-generic"] and t in GENERIC:
            return [], "D8-generic"
        if t in KEEP_SHORT:
            return None
        if on["D7-number-prefix"]:
            m = re.fullmatch(r"(?:\d{1,3}|(?:19|20)\d\d)\s+([a-z][a-z' .-]+)", t)
            if m and len(m.group(1).split()) <= 3:
                return [m.group(1).strip()], "D7-number-prefix"
            m = re.fullmatch(r"(.+?)\s+(?:(?:(?:round|rd)\s*\d+)|(?:(?:round|rd)\s*\d+\s+)?(?:19|20)\d\d)", t)
            if m and len(m.group(1).split()) <= 3:
                return [m.group(1).strip()], "D7-number-prefix"
            m = re.fullmatch(r"(?:round|rd)\s*\d+\s+([a-z].*)", t)          # "rd8 snetterton"
            if m:
                return [m.group(1).strip()], "D7-number-prefix"
            m = re.fullmatch(r"([a-z][a-z' .-]+?)\s+(\d{1,2})", t)            # "aaron zanotti 64"
            if (m and 2 <= len(m.group(1).split()) <= 3 and m.group(1).split()[0] not in MAKES
                    and m.group(1).split()[0] not in NOT_A_NAME):
                return [m.group(1).strip()], "D7-number-prefix"
        if on["D1-format-variants"] and t in canonical_form:
            return [canonical_form[t]], "D1-format-variants"
        words = t.split()
        if on["D10-long-tags"] and len(words) >= 5 and TITLE_LIKE.search(t):
            return split_known(t, 3, full=False), "D10-long-tags"
        if on["D11-compounds"] and 2 <= len(words) <= 4 and t not in NO_SPLIT:
            parts = split_known(t, 50, full=True)
            if parts and len(parts) >= 2 and not set(parts) & GENERIC and freq[t] < min(freq[x] for x in parts):
                if parts[-1] in MAKES and parts[0] not in MAKES:
                    return [t, parts[-1]], "D11-compounds"   # a team: keep it, add the make
                return parts, "D11-compounds"
        return None

    vocab = {t for t, c in freq.items() if c >= 3 and len(t.split()) < 5}
    maxn = max(len(v.split()) for v in vocab)

    def split_known(t, min_uses, full):
        """Greedy longest match of known tags inside t. With full, every word must be covered."""
        words, found, k = re.findall(r"[a-z0-9][a-z0-9'&.-]*", t), [], 0
        while k < len(words):
            for n in range(min(maxn, len(words) - k), 0, -1):
                p = " ".join(words[k:k + n])
                if p != t and p in vocab and freq[p] >= min_uses:
                    # D7: a race or round number inside a tag is stripped, not turned into a tag of its own
                    if not (DECISIONS["D7-number-prefix"] and INNER_NUMBER.fullmatch(p)):
                        found.append(p)
                    k += n
                    break
            else:
                if full:
                    return None
                k += 1
        return list(dict.fromkeys(found))

    def resolve(t, depth=0):
        r = step(t)
        if r is None or depth > 6:
            return [t], []
        out, rules = [], [r[1]]
        for n in r[0]:
            if n == t:
                out.append(t)
                continue
            o, rs = resolve(n, depth + 1)
            out += o
            rules += rs
        return out, rules

    mapping = {t: resolve(t) for t in freq}

    return mapping


def main():
    images = json.load(open(sys.argv[1]))
    freq = collections.Counter(t for i in images for t in tags_of(i))
    for t in MISSPELLINGS:      # known misspellings are corrected even if no photo had them in this export
        freq.setdefault(t, 0)
    mapping = build(freq)

    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "tag-cleanup-mapping.csv"), "w", newline="") as fh:
        w = csv.writer(fh, lineterminator="\n")
        w.writerow(["tag", "photos", "action", "becomes", "rules"])
        for t in sorted(freq, key=lambda x: (-freq[x], x)):
            outs, rules = mapping[t]
            outs = list(dict.fromkeys(outs))
            action = "keep" if outs == [t] else "drop" if not outs else "split" if len(outs) > 1 else "rename"
            w.writerow([t, freq[t], action, " | ".join(outs), " > ".join(dict.fromkeys(rules))])

    # the site's alias table: renames and splits only. Dropped tags aren't blocked from being added again (decided
    # 2026-12-21), so they have no entry.
    aliases = {}
    for t in sorted(freq):
        outs = list(dict.fromkeys(mapping[t][0]))
        if outs and outs != [t]:
            aliases[t] = outs
    with open(ALIASES_PATH, "w", newline="\n", encoding="utf-8") as fh:
        lines = [f" {json.dumps(k, ensure_ascii=False)}: {json.dumps(v, ensure_ascii=False)}" for k, v in aliases.items()]
        fh.write("{\n" + ",\n".join(lines) + "\n}\n")   # one alias per line, for readable diffs

    changed, after_freq = 0, collections.Counter()
    for i in images:
        before = tags_of(i)
        after = {n for t in before for n in mapping[t][0]}
        after_freq.update(after)
        if before and after != {t for t in before}:
            changed += 1
    rule_counts = collections.Counter()
    for t, (outs, rules) in mapping.items():
        if outs != [t]:
            rule_counts[rules[0]] += 1
    print(json.dumps({
        "photos": len(images), "photos_with_tags": sum(1 for i in images if tags_of(i)),
        "photos_changed": changed, "distinct_tags_before": len(freq), "distinct_tags_after": len(after_freq),
        "tags_changed_by_first_rule": dict(rule_counts.most_common()),
        "photos_left_with_no_tags": sum(1 for i in images if tags_of(i) and not {n for t in tags_of(i) for n in mapping[t][0]}),
        "needs_check": NEEDS_CHECK,
    }, indent=1))


if __name__ == "__main__":
    main()
