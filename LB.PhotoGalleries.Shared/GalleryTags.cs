using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LB.PhotoGalleries.Shared
{
    /// <summary>
    /// Works out tags for a photo from the gallery it's in.
    /// </summary>
    public static class GalleryTags
    {
        /// <summary>
        /// The circuits and road races that gallery names mention, as they're tagged. The same list as CIRCUITS in
        /// tools/tag-suggest/suggest_tags.py, which tagged the photos uploaded before the Worker did this.
        /// </summary>
        private static readonly string[] Circuits =
        [
            "brands hatch", "oulton park", "cadwell park", "donington park", "silverstone", "snetterton", "knockhill",
            "mallory park", "croft", "thruxton", "assen", "goodwood", "iom tt", "nw200"
        ];

        /// <summary>
        /// Returns the circuit a gallery's name says its photos are from, e.g. "brands hatch" for "British Superbikes - R1,
        /// Brands Hatch #1". Returns null if the photo already has a circuit, or the name has none or more than one.
        /// </summary>
        /// <param name="galleryName">The name of the gallery the photo is in.</param>
        /// <param name="tags">The tags the photo already has.</param>
        public static string GetMissingCircuit(string galleryName, IEnumerable<string> tags)
        {
            if (!galleryName.HasValue() || tags.Any(t => Circuits.Contains(t)))
                return null;

            // whole words only, so "Croft" isn't found in "Crofton"
            var words = $" {string.Join(' ', Regex.Split(galleryName.ToLowerInvariant(), "[^a-z0-9]+"))} ";
            var named = Circuits.Where(c => words.Contains($" {c} ")).ToList();
            return named.Count == 1 ? named[0] : null;
        }
    }
}
