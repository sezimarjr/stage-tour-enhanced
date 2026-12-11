using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace StageTourEnhanced
{
    /// The game keys genres without regard to case, so "Ballad", "BALLAD" and a built-in "ballad" must all
    /// end up as one genre: two spellings of the same name make the whole song list fail to load (issue #1).
    internal sealed class GenreKeys
    {
        private readonly Dictionary<string, string> _byName = new(StringComparer.OrdinalIgnoreCase);
        private readonly JsonObject _genres;

        public GenreKeys(JsonObject genres)
        {
            _genres = genres;
            if (genres == null) return;
            foreach (var kv in genres) _byName.TryAdd(kv.Key, kv.Key);
        }

        /// The spelling to use for a genre: the one already in the manifest (or used by an earlier song), if any.
        public string Resolve(string genre) => _byName.TryGetValue(genre, out var existing) ? existing : genre;

        /// Adds the genre to the manifest's genre list unless it is already there in some spelling.
        public void Add(string genre)
        {
            if (_byName.ContainsKey(genre)) return;
            _byName[genre] = genre;
            if (_genres != null && !_genres.ContainsKey(genre)) _genres[genre] = new JsonArray();
        }
    }
}
