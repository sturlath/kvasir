using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Kvasir.Data;

/// <summary>One feature of one user. The whole session is kept as JSON, the same shape as session.json.</summary>
public sealed class FeatureRow
{
    public required string OwnerId { get; set; }

    public required string Slug { get; set; }

    public required string FeatureId { get; set; }

    public required string Title { get; set; }

    public int Stage { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public required string Json { get; set; }
}

/// <summary>One context source of one user, without its document text.</summary>
public sealed class ContextSourceRow
{
    public required string OwnerId { get; set; }

    public required string SourceId { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public required string Json { get; set; }
}

/// <summary>The text of one document of a context source.</summary>
public sealed class ContextDocumentRow
{
    public required string OwnerId { get; set; }

    public required string SourceId { get; set; }

    public required string DocumentKey { get; set; }

    public required string Text { get; set; }
}

/// <summary>One user's settings. No secrets: those stay in the user's browser.</summary>
public sealed class UserSettingsRow
{
    public required string OwnerId { get; set; }

    public required string Json { get; set; }
}

/// <summary>
/// Kvasir's database in hosted mode. Every table starts its key with the owner's id, and every
/// store filters on it, so one user's rows are never read or written for another.
/// It also holds the key ring that protects sign-in cookies and the browser-stored secrets.
/// </summary>
public sealed class KvasirDbContext(DbContextOptions<KvasirDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public const int OwnerIdLength = 100;

    public DbSet<FeatureRow> Features => Set<FeatureRow>();

    public DbSet<ContextSourceRow> ContextSources => Set<ContextSourceRow>();

    public DbSet<ContextDocumentRow> ContextDocuments => Set<ContextDocumentRow>();

    public DbSet<UserSettingsRow> UserSettings => Set<UserSettingsRow>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<FeatureRow>(e =>
        {
            e.ToTable("Features");
            e.HasKey(f => new { f.OwnerId, f.Slug });
            e.Property(f => f.OwnerId).HasMaxLength(OwnerIdLength);
            e.Property(f => f.Slug).HasMaxLength(80);
            e.Property(f => f.FeatureId).HasMaxLength(40);
            e.Property(f => f.Title).HasMaxLength(300);
        });

        modelBuilder.Entity<ContextSourceRow>(e =>
        {
            e.ToTable("ContextSources");
            e.HasKey(s => new { s.OwnerId, s.SourceId });
            e.Property(s => s.OwnerId).HasMaxLength(OwnerIdLength);
            e.Property(s => s.SourceId).HasMaxLength(40);
            e.Property(s => s.Name).HasMaxLength(100);
        });

        modelBuilder.Entity<ContextDocumentRow>(e =>
        {
            e.ToTable("ContextDocuments");
            e.HasKey(d => new { d.OwnerId, d.SourceId, d.DocumentKey });
            e.Property(d => d.OwnerId).HasMaxLength(OwnerIdLength);
            e.Property(d => d.SourceId).HasMaxLength(40);
            e.Property(d => d.DocumentKey).HasMaxLength(20);
        });

        modelBuilder.Entity<UserSettingsRow>(e =>
        {
            e.ToTable("UserSettings");
            e.HasKey(s => s.OwnerId);
            e.Property(s => s.OwnerId).HasMaxLength(OwnerIdLength);
        });
    }
}

/// <summary>Lets the EF tools build the model for migrations without starting the web app.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<KvasirDbContext>
{
    public KvasirDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<KvasirDbContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=KvasirDesign;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
}
