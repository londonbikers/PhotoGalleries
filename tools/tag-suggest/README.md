# Tag suggestions from photo titles

Finds tags inside photo titles, for photos that lack them: tags the site already uses, and the people in `new-people.csv`. It only writes files for review; it doesn't change any data.

```bash
~/.venvs/cosmos/bin/python tools/cosmos-query.py prod --container Images \
    "SELECT i.id, i.GalleryId, i.Name, i.Tags FROM i" > /tmp/images.json
~/.venvs/cosmos/bin/python tools/cosmos-query.py prod "SELECT g.id, g.Name FROM g" > /tmp/galleries.json
~/.venvs/cosmos/bin/python tools/tag-suggest/suggest_tags.py /tmp/images.json /tmp/galleries.json
```

- `new-people.csv`: people named in at least three titles who weren't tags, approved as new tags on 2026-12-22. Edit it to add someone.
- `tag-suggestions.csv`: **the file to review.** One row per phrase and the tag it suggests, with how many photos would gain it.
- `tag-suggestions-photos.csv`: what each photo would gain, which is what gets applied. Not committed: it's large, and the script rebuilds it.

## Rules

1. The longest phrase wins: "hm plant honda" is matched as the team. A team also gets its make (`honda`), as in the tag clean-up.
2. Old names go through the alias table, so "British Superbikes" suggests `bsb`.
3. A single word is only suggested if at least 40% of the tagged photos with it in their title have it as a tag (over at least 10 photos). That drops words like "front" and "guy". Race classes (`ALWAYS`) are the exception. First names alone are never suggested.
4. A name may be one letter out ("Marq Marquez" suggests `marc marquez`), but only if the tag's spelling is the commoner one. The rest are printed as tags that may themselves be misspelled.
   Short first names count as the same name ("Dave Paton" suggests `david paton`), if only one tag fits.
5. Years, race numbers and round numbers are never suggested.
6. When a title names someone before a numbered rider ("Jodi 7 Michael Laverty Samsung Honda"), the photo is of that person, so the rider isn't suggested. The team, event and circuit still are. `FIRST_NAMES` lists who this applies to; photos naming several riders keep them all.
7. A photo with no circuit gets one from a corner in its title that only one place has ("Paddock Hill Bend" suggests `brands hatch`), or from its gallery's name. On prod, gallery names agreed with the photo's own circuit 30,071 times and disagreed 95 times.

`agreement` is how many tagged photos with the phrase in their title already have the tag. A low figure on a name usually means the tag was forgotten, not that it's wrong.

Decided on 2026-12-22: "MCE" titles suggest the sponsor (`mce insurance`) as well as `bsb`, and photos that already have tags gain the ones they lack.

To reject a suggestion, add the tag to `SKIP`, or the spelling to `NOT_THE_SAME`, and run it again.

## Applying them

`LB.PhotoGalleries.TagMigration` adds the suggested tags, with the same pacing, logs and undo as the tag clean-up (see its [README](../tag-cleanup/README.md)). It never removes a tag, but it does replace old names using the alias table.

Export the photos and run the script again just before applying. For Test or dev, use prod's export for the rules and theirs for the photos:

```bash
~/.venvs/cosmos/bin/python tools/cosmos-query.py test --container Images \
    "SELECT i.id, i.GalleryId, i.Name, i.Tags FROM i" > /tmp/test-images.json
~/.venvs/cosmos/bin/python tools/cosmos-query.py test "SELECT g.id, g.Name FROM g" > /tmp/test-galleries.json
~/.venvs/cosmos/bin/python tools/tag-suggest/suggest_tags.py /tmp/images.json /tmp/galleries.json \
    --for /tmp/test-images.json /tmp/test-galleries.json --photos-out tools/tag-suggest/tag-suggestions-photos-test.csv

dotnet run --project LB.PhotoGalleries.TagMigration -- test dry-run --suggestions tools/tag-suggest/tag-suggestions-photos-test.csv
dotnet run --project LB.PhotoGalleries.TagMigration -- test apply --max-ru 250 --suggestions tools/tag-suggest/tag-suggestions-photos-test.csv

dotnet run --project LB.PhotoGalleries.TagMigration -- prod apply --max-ru 250 --confirm prod --suggestions tools/tag-suggest/tag-suggestions-photos.csv
```

Don't apply the same file again weeks later: it would put back any suggested tag someone has since removed.

## Tags renamed on the site

Administrators can rename, merge and delete tags at `/admin/tags`. Those renames are kept in the `TagChanges` container,
not in `TagAliases.json`, and this script doesn't read them. Before running it again, check the suggestions don't bring back
a name that has since been changed. `TagChanges` also has the tags each photo had before a change, in documents whose
`PartitionKey` is the id of the change.
