using CrdbEfConcurrency.Plumbing;
using Microsoft.EntityFrameworkCore;

namespace CrdbEfConcurrency.Models;

public class AppProduct
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public int Version { get; set; }
}

public class AppManagedContext : DbContext
{
    public DbSet<AppProduct> Products => Set<AppProduct>();
    protected override void OnConfiguring(DbContextOptionsBuilder b) => Db.Configure(b);
    protected override void OnModelCreating(ModelBuilder mb)
    {
        var e = mb.Entity<AppProduct>();
        e.ToTable("app_product");
        e.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(p => p.Name).HasColumnName("name");
        e.Property(p => p.Price).HasColumnName("price");
        e.Property(p => p.Version).HasColumnName("version").IsConcurrencyToken();
    }

    public override int SaveChanges()
    {
        Bump();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Bump();
        return base.SaveChangesAsync(cancellationToken);
    }

    // OriginalValue stays put and lands in the WHERE clause; CurrentValue is what we write.
    private void Bump()
    {
        foreach (var entry in ChangeTracker.Entries<AppProduct>()
                     .Where(e => e.State == EntityState.Modified))
        {
            entry.Property(p => p.Version).CurrentValue =
                entry.Property(p => p.Version).OriginalValue + 1;
        }
    }
}
