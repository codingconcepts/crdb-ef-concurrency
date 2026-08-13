using CrdbEfConcurrency.Plumbing;
using Microsoft.EntityFrameworkCore;

namespace CrdbEfConcurrency.Models;

public class TriggerProduct
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public int Version { get; set; }
}

public class TriggerContext : DbContext
{
    public DbSet<TriggerProduct> Products => Set<TriggerProduct>();
    protected override void OnConfiguring(DbContextOptionsBuilder b) => Db.Configure(b);
    protected override void OnModelCreating(ModelBuilder mb)
    {
        var e = mb.Entity<TriggerProduct>();
        e.ToTable("trigger_product");
        e.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(p => p.Name).HasColumnName("name");
        e.Property(p => p.Price).HasColumnName("price");
        e.Property(p => p.Version).HasColumnName("version")
            .IsConcurrencyToken()
            .ValueGeneratedOnAddOrUpdate();
    }
}
