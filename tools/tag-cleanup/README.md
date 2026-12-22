# Tag clean-up

Proposed one-off clean-up of photo tags: merging duplicates, fixing misspellings and dropping junk. It's the first step towards better tag suggestions for photos.

**Status:** decisions made on 2026-12-21. Nothing has been applied to any database yet.

## Files

- `tag_cleanup.py` holds the rules. It reads an export of image tags and writes the mapping. It never writes to Cosmos.
- `tag-cleanup-mapping.csv` has one row per existing tag: the tag, how many photos have it, the action (keep, rename, split or drop), what it becomes, and the rules that applied. It was generated from prod on 2026-12-21. The migration job will read it.
- `LB.PhotoGalleries.Shared/TagAliases.json` (written by the same script) is the site's alias table: every renamed or split tag, mapped to what it became. The site uses it when tags are added, to redirect old tag URLs and to widen searches. Dropped tags have no entry, so nothing is blocked.

To regenerate both:

```bash
~/.venvs/cosmos/bin/python tools/cosmos-query.py prod --container Images \
    "SELECT i.Name, i.Caption, i.Tags, i.GalleryId FROM i" > /tmp/images.json
~/.venvs/cosmos/bin/python tools/tag-cleanup/tag_cleanup.py /tmp/images.json
```

## Effect on prod (2026-12-21)

| | Before | After |
|---|---|---|
| Distinct tags | 5,395 | 3,894 |
| Photos whose tags change | | 21,235 of 30,962 tagged |
| Photos left with no tags | | 4 |

## Decisions

Uses = the number of photo–tag pairs the rule changes.

| # | Rule | Decision | Tags | Uses | Examples |
|---|---|---|---|---|---|
| D1 | Merge spacing, punctuation and plural variants into the most-used form | Yes, except "superbikes" | 216 | 5,515 | gsxr1000 / gsx-r1000 → gsx-r 1000, round4 → round 4, rideout → ride-out |
| D2 | Correct misspellings (hand-checked list) | Yes | 85 | 947 | kawaski → kawasaki, ruichi kiyonari → ryuichi kiyonari, andrew harbon → andrew harbron |
| D3 | Merge synonyms | Yes | 24 | 10,867 | british superbikes → bsb, wsb / world superbikes → sbk, mce → mce insurance, lb.com → londonbikers |
| D4 | Drop year and month tags | Yes | 20 | 17,658 | 2011, april |
| D5 | Drop round and race numbers ("round 4", "rd2") | **No** | | | |
| D6 | Drop bare numbers ("7", "33") | **No** | | | |
| D7 | Strip race numbers, round numbers and years from inside tags | Yes | 286 | 6,022 | 33 tommy hill → tommy hill, bsb 2014 → bsb, rd8 snetterton → snetterton, aaron zanotti 64 → aaron zanotti |
| D8 | Drop words that fit every photo on the site | Yes | 15 | 13,656 | motorcycles, racing, track, england, united kingdom |
| D9 | Drop template leftovers and junk | Yes | 12 | 2,009 | "=", "general tags (optional)", "1 bsb champ 2008" |
| D10 | Split whole titles saved as one tag into known tags | Yes | 853 | 1,843 | mce insurance bsb donington park rd9 → mce insurance + bsb + donington park |
| D11 | Split compound tags into well-used parts; for team names, keep the team and add the make | Yes | 61 | 1,483 | thruxton bsb → thruxton + bsb, yamaha r6 → yamaha + r6, rapid solicitors kawasaki → kept + kawasaki |

Notes on the decisions:

- **D1:** "superbikes" is not merged into "superbike", because it can mean World Superbikes, the race series.
- **D3:** merged tags use their most-used name: `bsb`, `bss`, `sbk`, `nw200`, `iom tt`.
- **D5 and D6:** existing standalone tags such as "round 4" and "7" are kept. A number inside a longer tag is still stripped (D7) and never becomes a tag of its own.
- **D8:** "london" is kept, because it says where the photo was taken.
- **D10:** only words that are already tags survive the split. Other words, such as some rider names, stay in the photo titles, so search still finds them.

**Spellings checked online:** Andrew Harbron, Jesse Trayler (National Superstock, MSS Colchester Kawasaki) and James "Jamie" Whitham (former racer and commentator).

## Running the migration

`LB.PhotoGalleries.TagMigration` applies the mapping to every tagged photo. For each one it:
- stores the result in the `Tags` list and removes the old `TagsCsv` string;
- writes with a patch that only succeeds if the photo hasn't changed since it was read. If it has changed, the job reads it again and works it out afresh;
- skips the photo if it's already right, so stopping (Ctrl+C) and rerunning is safe.

It fetches the Cosmos key with `az` when it runs: the read-only key for `dry-run`, a read-write key for `apply` and `undo`. Sign in first with `BROWSER=echo az login` (see the main README).

```bash
# see what would change; writes nothing
dotnet run --project LB.PhotoGalleries.TagMigration -- test dry-run

# try a few, then the rest. --max-ru keeps the job's average use of the shared 500 RU/s down
dotnet run --project LB.PhotoGalleries.TagMigration -- test apply --limit 20
dotnet run --project LB.PhotoGalleries.TagMigration -- test apply --max-ru 250

# prod needs --confirm prod to write. run it overnight, when the site is quietest
dotnet run --project LB.PhotoGalleries.TagMigration -- prod apply --max-ru 250 --confirm prod

# put tags back from an apply log; photos whose tags were edited since are left alone
dotnet run --project LB.PhotoGalleries.TagMigration -- test undo --log tools/tag-cleanup/logs/<apply log>.jsonl
```

Each run writes a log to `tools/tag-cleanup/logs/`, one JSON line per photo that needs changing: its tags before, its tags after, and what happened. The logs aren't committed, so keep the prod apply log somewhere safe: it's what `undo` needs.

The prod dry run on 2026-12-21 read all 30,962 tagged photos for 1,511 RU. Every one needs writing, because they all move from the string to the list; 21,409 of them also have tags that change. On dev (2026-12-21) a write cost 13 RU on average, and the job held its 100 RU/s limit. At that rate prod's 30,962 writes come to about 400,000 RU. An `undo` costs about the same.

**Choosing `--max-ru` for prod.** The tool's default of 100 is cautious; for prod use 250, overnight: about 27 minutes. Prod's usage over the 7 days to 2026-12-21, from the account's Azure Monitor metrics:

| | Typical hour | 95th percentile hour | Busiest hour |
|---|---|---|---|
| Average use | 4 RU/s | 8 RU/s | 42 RU/s |
| Peak moment in the hour | 69% of the 500 RU/s | 100% | 100% |

So the site uses about 1% on average, but short bursts (several queries for one page) already reach the full 500 RU/s in most hours. The job's steady load sits underneath them, so the higher `--max-ru`, the more often a burst is throttled. Cosmos makes throttled requests retry, which shows as a slower page, not an error. 250 leaves about half the capacity for bursts; 400 takes about 17 minutes, with more chance of slow pages meanwhile.

## Before applying it

1. **Tags stored as a list, exact tag matching, old tag URLs and tidying new tags:** done. Photos keep a `Tags` list, tag pages match whole tags, old tag URLs redirect (e.g. /t/british%20superbikes → /t/bsb), and every new tag goes through `PhotoTags.Add()` with the alias table.
2. **The migration job:** built (see above). Run it on Test first, then prod.

   Deploy the web app and the Worker before running it: older code drops the `Tags` list when it saves a photo. Until the job has run, tag pages don't list photos that haven't been migrated (accepted on 2026-12-21). Search covers both.
3. **Run:** Test on 2026-12-21 (22,505 photos), prod and dev on 2026-12-22 (30,962 and 1,513 photos, no errors). No photo has `TagsCsv` any more.
4. **Afterwards:** the `TagsCsv` fallback is gone from the model and the search query. An undo puts `TagsCsv` back, which this site no longer reads, so undoing also means deploying the code from before that change.
