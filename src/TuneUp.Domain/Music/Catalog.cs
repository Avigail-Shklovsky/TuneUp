namespace TuneUp.Domain.Music;

// The shared music catalog: artists, albums, tracks and genres, the same for every user.
// ExternalId is the provider's id (Spotify today). Analysis and recommendations work on these entities,
// never on provider responses, so another provider can feed the same catalog later.

public class Genre
{
    public int Id { get; private set; }

    /// <summary>Lower-case, as Spotify returns them (e.g. "alternative rock").</summary>
    public string Name { get; private set; } = null!;

    private Genre() { }

    public static Genre Create(string name) => new() { Name = name.Trim().ToLowerInvariant() };
}

public class Artist
{
    public Guid Id { get; private set; }
    public string ExternalId { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? ImageUrl { get; private set; }

    /// <summary>When genres were last read from the provider. Null: not known yet (track listings don't include them).</summary>
    public DateTimeOffset? GenresUpdatedAt { get; private set; }

    public List<Genre> Genres { get; private set; } = [];

    private Artist() { }

    public static Artist Create(string externalId, string name, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(now), ExternalId = externalId, Name = name };

    public void UpdateDetails(string name, string? imageUrl)
    {
        Name = name;
        // Simplified artist objects (inside tracks) have no images; don't erase one we already have.
        ImageUrl = imageUrl ?? ImageUrl;
    }

    public void SetGenres(IEnumerable<Genre> genres, DateTimeOffset now)
    {
        Genres.Clear();
        Genres.AddRange(genres);
        GenresUpdatedAt = now;
    }
}

public class Album
{
    public Guid Id { get; private set; }
    public string ExternalId { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? ImageUrl { get; private set; }

    /// <summary>As provided: "1969-09-26", "1969-09" or "1969".</summary>
    public string? ReleaseDate { get; private set; }

    private Album() { }

    public static Album Create(string externalId, string name, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(now), ExternalId = externalId, Name = name };

    public void UpdateDetails(string name, string? imageUrl, string? releaseDate)
    {
        Name = name;
        ImageUrl = imageUrl ?? ImageUrl;
        ReleaseDate = releaseDate ?? ReleaseDate;
    }
}

public class Track
{
    public Guid Id { get; private set; }
    public string ExternalId { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public Guid? AlbumId { get; private set; }
    public Album? Album { get; private set; }
    public int DurationMs { get; private set; }
    public bool Explicit { get; private set; }

    public List<TrackArtist> Artists { get; private set; } = [];

    // Audio features. Spotify no longer provides these to new apps (Nov 2024),
    // so they stay empty until another source (or our own analysis) fills them.
    public double? Tempo { get; private set; }
    public double? Energy { get; private set; }
    public double? Danceability { get; private set; }
    public double? Acousticness { get; private set; }
    public double? Instrumentalness { get; private set; }
    public double? Valence { get; private set; }

    private Track() { }

    public static Track Create(string externalId, string name, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(now), ExternalId = externalId, Name = name };

    public void UpdateDetails(string name, Guid? albumId, int durationMs, bool isExplicit)
    {
        Name = name;
        AlbumId = albumId ?? AlbumId;
        DurationMs = durationMs;
        Explicit = isExplicit;
    }

    /// <summary>Credits in billing order (main artist first).</summary>
    public void SetArtists(IReadOnlyList<Guid> artistIds)
    {
        Artists.Clear();
        // Providers occasionally credit the same artist twice; keep the first billing.
        var position = 0;
        foreach (var artistId in artistIds.Distinct())
        {
            Artists.Add(new TrackArtist(Id, artistId, position++));
        }
    }
}

public class TrackArtist(Guid trackId, Guid artistId, int position)
{
    public Guid TrackId { get; private set; } = trackId;
    public Guid ArtistId { get; private set; } = artistId;
    public Artist? Artist { get; private set; }
    public int Position { get; private set; } = position;
}
