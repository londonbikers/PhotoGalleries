#!/usr/bin/env python3
"""
Suggests tags for photos from their titles, using only tags the site already has. Writes a review file; changes no data.

Input: a JSON array of images, exported with tools/cosmos-query.py, e.g.
  tools/cosmos-query.py prod --container Images \
      "SELECT i.id, i.GalleryId, i.Name, i.Tags FROM i" > images.json
  tools/tag-suggest/suggest_tags.py images.json

Output, next to this script:
  tag-suggestions.csv         one row per phrase found in titles and the tag it suggests: this is the file to review
  tag-suggestions-photos.csv  the tags each photo would gain (not committed: large, and rebuilt from the above)

To make the photos file for another database, using the rules learned from prod's photos:
  tools/tag-suggest/suggest_tags.py images.json --for test-images.json --photos-out test-photos.csv

See README.md for the rules.
"""
import argparse
import collections
import csv
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "tag-cleanup"))
import tag_cleanup as cleanup  # noqa: E402

ALIASES = os.path.join(HERE, "..", "..", "LB.PhotoGalleries.Shared", "TagAliases.json")

# a single word is only suggested if people already tag with it: on photos that have tags and the word in their title,
# at least this share must have it as a tag, over at least this many photos
MIN_WORD_AGREEMENT = 0.4
MIN_WORD_PHOTOS = 10

# names can be one letter out ("marq marquez"), if they're at least this long
MIN_FUZZY_LENGTH = 9

# never suggested: sessions and round numbers say nothing useful by themselves
SESSION = re.compile(r"\b(round|rd|race|r|heat|lap|day|practice|qualifying)\s*\d+\b|^\W|\b(19|20)\d\d\b|\"")

# existing tags that aren't worth spreading, and near spellings that are really someone or something else
SKIP = {"show.exhibitiion", "andrew&7", "race day", "north west", "practise start", "pracrice session", "race",
        "claire", "marc", "iain", "jack"}  # first names alone
NOT_THE_SAME = {("camel yamaha", "came yamaha"), ("ross walker", "ross walter"), ("crash damaged", "crash damage"),
                ("race race", "race face"), ("race pace", "race face"), ("pitlane wall", "pitlane walk"),
                ("dave johnston", "dave johnson"), ("david johnston", "david johnson"), ("davo johnson", "dave johnson"),
                ("kate martin", "katie martin")}

# single words worth suggesting although people often left them out: the classes and kinds of racing
ALWAYS = {"superbike", "supersport", "superstock", "supercross", "motocross", "moto2", "moto3"}


def words(text):
    return re.findall(r"[a-z0-9]+(?:'[a-z]+)?", (text or "").lower().replace("\u2019", "'"))


def one_letter_out(a, b):
    if a == b or abs(len(a) - len(b)) > 1:
        return False
    i = 0
    while i < min(len(a), len(b)) and a[i] == b[i]:
        i += 1
    return a[i + 1:] == b[i + 1:] or a[i:] == b[i + 1:] or a[i + 1:] == b[i:]


class Matcher:
    def __init__(self, images, aliases):
        self.freq = collections.Counter(t for i in images for t in set(i.get("Tags") or []))
        self.phrases = {}
        for tag in self.freq:
            if self.usable(tag):
                self.phrases[" ".join(words(tag))] = [tag]
        for old, new in aliases.items():
            targets = [t for t in ([new] if isinstance(new, str) else new) if self.usable(t)]
            if targets and not re.search(r"\d", old):
                self.phrases.setdefault(" ".join(words(old)), targets)
        self.phrases.pop("", None)
        self.longest = max(len(p.split()) for p in self.phrases)
        # only real tags, without digits: a different number is never a spelling mistake
        self.names = collections.defaultdict(list)
        for phrase, tags in self.phrases.items():
            if (" " in phrase and len(phrase) >= MIN_FUZZY_LENGTH and not re.search(r"\d", phrase)
                    and " ".join(words(tags[0])) == phrase):
                self.names[(phrase.count(" "), phrase[0])].append(phrase)
        self.fuzzy = {}

    @staticmethod
    def usable(tag):
        return (len(tag) >= 3 and tag not in cleanup.GENERIC and tag not in cleanup.JUNK and tag not in SKIP
                and not re.fullmatch(r"[\d\s]+", tag) and not SESSION.search(tag))

    def lookup(self, phrase):
        """The tags a phrase suggests, or None, and how it matched."""
        if phrase in self.phrases:
            return self.phrases[phrase], "exact"
        if " " not in phrase or len(phrase) < MIN_FUZZY_LENGTH or re.search(r"\d", phrase):
            return None, None
        if phrase not in self.fuzzy:
            near = [p for p in self.names[(phrase.count(" "), phrase[0])] if self.similar(p, phrase)]
            near = [p for p in near if (phrase, self.phrases[p][0]) not in NOT_THE_SAME]
            self.fuzzy[phrase] = self.phrases[near[0]] if len(near) == 1 else None
        return self.fuzzy[phrase], "spelling"

    @staticmethod
    def similar(a, b):
        """One letter out in one word of four or more letters, the other words the same."""
        differ = [(x, y) for x, y in zip(a.split(), b.split()) if x != y]
        return (len(differ) == 1 and min(map(len, differ[0])) >= 4 and one_letter_out(*differ[0])
                and differ[0][0] + "s" != differ[0][1] and differ[0][1] + "s" != differ[0][0])

    def match(self, title):
        """(phrase, tag, how) for each tag found in a title, longest phrases first, none overlapping or crossing a comma."""
        return [m for part in re.split(r"[;,|/]", title or "") for m in self.match_part(part)]

    def match_part(self, text):
        w = words(text)
        found = []
        i = 0
        while i < len(w):
            for n in range(min(self.longest, len(w) - i), 0, -1):
                phrase = " ".join(w[i:i + n])
                tags, how = self.lookup(phrase)
                if tags:
                    found += [(phrase, t, how) for t in tags]
                    # a team is tagged with its make too, as in the tag clean-up
                    makes = [m for m in cleanup.MAKES if f" {m} " in f" {phrase} " and m not in tags]
                    found += [(phrase, m, "make") for m in makes if len(phrase.split()) > 1]
                    i += n
                    break
            else:
                i += 1
        return found


def current_tags(image, aliases):
    """A photo's tags with old names replaced, as the apply step will leave them."""
    return {new for t in image.get("Tags") or [] for new in aliases.get(t, [t])}


def suggest(images, aliases, target):
    """Learns from images, then suggests tags for target."""
    images = [{**i, "Tags": sorted(current_tags(i, aliases))} for i in images]
    target = [{**i, "Tags": sorted(current_tags(i, aliases))} for i in target]
    matcher = Matcher(images, aliases)
    matches = {i["id"]: matcher.match(i.get("Name")) for i in images}

    # a near spelling is only trusted if the tag's spelling is the commoner of the two, counting tags and titles:
    # otherwise the tag may be the one misspelled
    titles = collections.Counter(m for ms in matches.values() for m in set(ms) if m[2] == "spelling")
    exact = collections.Counter(m[1] for ms in matches.values() for m in set(ms) if m[2] == "exact" and m[0] == " ".join(words(m[1])))
    doubtful = {m: n for m, n in titles.items() if n >= matcher.freq[m[1]] + exact[m[1]]}
    matches = {k: [m for m in ms if m not in doubtful] for k, ms in matches.items()}

    seen, agreed = collections.Counter(), collections.Counter()
    for image in images:
        tags = set(image.get("Tags") or [])
        if tags:
            for phrase, tag, _ in set(matches[image["id"]]):
                seen[phrase, tag] += 1
                agreed[phrase, tag] += tag in tags

    def good(phrase, tag):
        if " " in phrase or phrase in ALWAYS:
            return True
        n = seen[phrase, tag]
        return n >= MIN_WORD_PHOTOS and agreed[phrase, tag] / n >= MIN_WORD_AGREEMENT

    rows = {}
    per_photo = []
    for image in target:
        tags = set(image.get("Tags") or [])
        new = []
        for phrase, tag, how in matcher.match(image.get("Name")):
            if (phrase, tag, how) in doubtful:
                continue
            if tag in tags or tag in new or not good(phrase, tag):
                continue
            new.append(tag)
            row = rows.setdefault((phrase, tag), {"phrase": phrase, "tag": tag, "match": how, "untagged photos": 0,
                                                  "tagged photos": 0, "example": image["Name"].strip()})
            row["tagged photos" if tags else "untagged photos"] += 1
        if new:
            per_photo.append((image["id"], image["GalleryId"], image["Name"], "|".join(sorted(tags)), "|".join(new)))
    for (phrase, tag), row in rows.items():
        n = seen[phrase, tag]
        row["photos with the tag now"] = matcher.freq[tag]
        row["agreement"] = f"{agreed[phrase, tag] / n:.0%}" if n else ""
    return sorted(rows.values(), key=lambda r: -(r["untagged photos"] + r["tagged photos"])), per_photo, doubtful


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("images", help="the export to learn from: prod's")
    parser.add_argument("--for", dest="target", help="another database's export, to make its photos file only")
    parser.add_argument("--photos-out", default=os.path.join(HERE, "tag-suggestions-photos.csv"))
    args = parser.parse_args()
    if args.target and args.photos_out == parser.get_default("photos_out"):
        parser.error("--for needs --photos-out, so prod's file isn't replaced")

    def load(path):
        with open(path, encoding="utf-8") as f:
            return json.load(f)

    images = load(args.images)
    target = load(args.target) if args.target else images
    rows, per_photo, doubtful = suggest(images, load(ALIASES), target)

    with open(args.photos_out, "w", newline="", encoding="utf-8") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(["id", "gallery id", "title", "tags now", "suggested"])
        writer.writerows(per_photo)

    untagged = sum(1 for i in target if not i.get("Tags"))
    gained = sum(1 for p in per_photo if not p[3])
    print(f"Photos: {len(target)}, untagged: {untagged}")
    print(f"Untagged photos that would get tags: {gained} ({gained / max(untagged, 1):.0%})")
    print(f"Tagged photos that would gain more: {len(per_photo) - gained}")
    print(f"Tags added: {sum(p[4].count('|') + 1 for p in per_photo)}, from {len(rows)} phrases "
          f"({sum(r['match'] == 'spelling' for r in rows)} by near spelling)")
    if args.target:
        return

    columns = ["phrase", "tag", "match", "untagged photos", "tagged photos", "photos with the tag now", "agreement", "example"]
    with open(os.path.join(HERE, "tag-suggestions.csv"), "w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, columns, lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
    print("\nNot suggested, as the tag may be the one misspelled (title -> tag):")
    for (phrase, tag, _), n in sorted(doubtful.items(), key=lambda d: -d[1])[:40]:
        print(f"  {n:4} {phrase} -> {tag}")


if __name__ == "__main__":
    main()
