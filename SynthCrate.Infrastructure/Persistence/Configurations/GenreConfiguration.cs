using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Persistence.Configurations;

/// <summary>
/// The seeded genre list (D50, PD108, approved by Phi 2026-12-07): 15 electronic families and 37 sub-genres, with fixed
/// ids so the seed, the migration and the tests name the same rows. The slugs follow <c>GenreSlug</c> (a test holds
/// them to it) and never change (GS3). Admins add, rename and switch off genres afterwards; a later change to this
/// list is a new migration.
/// </summary>
public static class GenreSeed
{
    public sealed record Row(Guid Id, string Name, string Slug, Guid? ParentGenreId);

    // Families: the last byte is the family's number in the PD108 list (alphabetical on 2026-12-07).
    public static readonly Guid AfroAndLatin = new("5c7a9e10-3b2d-4f61-8a0c-000000000001");
    public static readonly Guid AmbientExperimental = new("5c7a9e10-3b2d-4f61-8a0c-000000000002");
    public static readonly Guid BassClub = new("5c7a9e10-3b2d-4f61-8a0c-000000000003");
    public static readonly Guid DancePop = new("5c7a9e10-3b2d-4f61-8a0c-000000000004");
    public static readonly Guid Downtempo = new("5c7a9e10-3b2d-4f61-8a0c-000000000005");
    public static readonly Guid DrumAndBass = new("5c7a9e10-3b2d-4f61-8a0c-000000000006");
    public static readonly Guid Electro = new("5c7a9e10-3b2d-4f61-8a0c-000000000007");
    public static readonly Guid Electronica = new("5c7a9e10-3b2d-4f61-8a0c-000000000008");
    public static readonly Guid HardDance = new("5c7a9e10-3b2d-4f61-8a0c-000000000009");
    public static readonly Guid House = new("5c7a9e10-3b2d-4f61-8a0c-00000000000a");
    public static readonly Guid IndieDance = new("5c7a9e10-3b2d-4f61-8a0c-00000000000b");
    public static readonly Guid MelodicHouseAndTechno = new("5c7a9e10-3b2d-4f61-8a0c-00000000000c");
    public static readonly Guid Synthwave = new("5c7a9e10-3b2d-4f61-8a0c-00000000000d");
    public static readonly Guid Techno = new("5c7a9e10-3b2d-4f61-8a0c-00000000000e");
    public static readonly Guid Trance = new("5c7a9e10-3b2d-4f61-8a0c-00000000000f");

    public static readonly IReadOnlyList<Row> Families =
    [
        new(AfroAndLatin, "Afro & Latin", "afro-and-latin", null),
        new(AmbientExperimental, "Ambient / Experimental", "ambient-experimental", null),
        new(BassClub, "Bass / Club", "bass-club", null),
        new(DancePop, "Dance / Pop", "dance-pop", null),
        new(Downtempo, "Downtempo", "downtempo", null),
        new(DrumAndBass, "Drum & Bass", "drum-and-bass", null),
        new(Electro, "Electro", "electro", null),
        new(Electronica, "Electronica", "electronica", null),
        new(HardDance, "Hard Dance", "hard-dance", null),
        new(House, "House", "house", null),
        new(IndieDance, "Indie Dance", "indie-dance", null),
        new(MelodicHouseAndTechno, "Melodic House & Techno", "melodic-house-and-techno", null),
        new(Synthwave, "Synthwave", "synthwave", null),
        new(Techno, "Techno", "techno", null),
        new(Trance, "Trance", "trance", null),
    ];

    // Sub-genres: the last two bytes are the family's number and the sub-genre's number within it.
    public static readonly IReadOnlyList<Row> SubGenres =
    [
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000101"), "Afro House", "afro-and-latin-afro-house", AfroAndLatin),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000102"), "Amapiano", "afro-and-latin-amapiano", AfroAndLatin),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000103"), "Brazilian Funk", "afro-and-latin-brazilian-funk", AfroAndLatin),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000104"), "Latin Electronic", "afro-and-latin-latin-electronic", AfroAndLatin),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000301"), "140 / Grime", "bass-club-140-grime", BassClub),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000302"), "Breaks / UK Bass", "bass-club-breaks-uk-bass", BassClub),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000303"), "Dubstep", "bass-club-dubstep", BassClub),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000304"), "Trap / Future Bass", "bass-club-trap-future-bass", BassClub),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000305"), "UK Garage / Bassline", "bass-club-uk-garage-bassline", BassClub),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000401"), "Mainstage", "dance-pop-mainstage", DancePop),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000501"), "Chillout", "downtempo-chillout", Downtempo),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000502"), "Lo-fi", "downtempo-lo-fi", Downtempo),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000601"), "Jump Up", "drum-and-bass-jump-up", DrumAndBass),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000602"), "Liquid", "drum-and-bass-liquid", DrumAndBass),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000603"), "Neurofunk", "drum-and-bass-neurofunk", DrumAndBass),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000901"), "Hardcore", "hard-dance-hardcore", HardDance),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000902"), "Hardstyle", "hard-dance-hardstyle", HardDance),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000903"), "Neo Rave", "hard-dance-neo-rave", HardDance),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000a01"), "Bass House", "house-bass-house", House),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000a02"), "Deep House", "house-deep-house", House),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000a03"), "Funky House", "house-funky-house", House),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000a04"), "Jackin House", "house-jackin-house", House),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000a05"), "Melodic House", "house-melodic-house", House),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000a06"), "Organic House", "house-organic-house", House),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000a07"), "Progressive House", "house-progressive-house", House),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000a08"), "Tech House", "house-tech-house", House),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000b01"), "Indie Tech", "indie-dance-indie-tech", IndieDance),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000b02"), "Nu Disco / Disco", "indie-dance-nu-disco-disco", IndieDance),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000d01"), "Darksynth", "synthwave-darksynth", Synthwave),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000d02"), "Outrun", "synthwave-outrun", Synthwave),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000e01"), "Hard Techno", "techno-hard-techno", Techno),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000e02"), "Minimal / Deep Tech", "techno-minimal-deep-tech", Techno),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000e03"), "Peak Time / Driving", "techno-peak-time-driving", Techno),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000e04"), "Raw / Deep / Hypnotic", "techno-raw-deep-hypnotic", Techno),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000f01"), "Main Floor", "trance-main-floor", Trance),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000f02"), "Psy-Trance", "trance-psy-trance", Trance),
        new(new("5c7a9e10-3b2d-4f61-8a0c-000000000f03"), "Raw / Deep / Hypnotic", "trance-raw-deep-hypnotic", Trance),
    ];

    public static IEnumerable<Row> All => Families.Concat(SubGenres);

    /// <summary>The id of the seeded sub-genre with this slug (for example <c>house-deep-house</c>).</summary>
    public static Guid SubGenre(string slug) => SubGenres.Single(s => s.Slug == slug).Id;
}

/// <summary>Genres (risk-areas P1.1; families, sub-genres, <c>IsActive</c> and the seed since D50).</summary>
public class GenreConfiguration : IEntityTypeConfiguration<Genre>
{
    public void Configure(EntityTypeBuilder<Genre> builder)
    {
        builder.ToTable("genres");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Name).HasMaxLength(Genre.NameMaxLength).IsRequired();
        builder.Property(g => g.Slug).HasMaxLength(80).IsRequired();
        builder.Property(g => g.IsActive).IsRequired().HasDefaultValue(true);
        builder.Ignore(g => g.IsFamily);

        builder.HasOne<Genre>()
               .WithMany()
               .HasForeignKey(g => g.ParentGenreId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(g => g.Slug).IsUnique().HasDatabaseName("ix_genres_slug");
        builder.HasIndex(g => g.ParentGenreId).HasDatabaseName("ix_genres_parent_genre_id");
        builder.HasIndex(g => new { g.IsActive, g.Name }).HasDatabaseName("ix_genres_is_active_name");

        // Families first, then the sub-genres that point at them.
        builder.HasData(GenreSeed.All.Select(g => new { g.Id, g.Name, g.Slug, g.ParentGenreId, IsActive = true }));
    }
}
