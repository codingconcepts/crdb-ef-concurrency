using CrdbEfConcurrency.Plumbing;
using Microsoft.EntityFrameworkCore;

namespace CrdbEfConcurrency.Models;

public class TouchProduct
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class TouchContext : DbContext
{
    public DbSet<TouchProduct> Products => Set<TouchProduct>();
    protected override void OnConfiguring(DbContextOptionsBuilder b) => Db.Configure(b);
    protected override void OnModelCreating(ModelBuilder mb)
    {
        var e = mb.Entity<TouchProduct>();
        e.ToTable("touch_product");
        e.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(p => p.Name).HasColumnName("name");
        e.Property(p => p.Price).HasColumnName("price");
        e.Property(p => p.UpdatedAt).HasColumnName("updated_at")
            .IsConcurrencyToken()
            .ValueGeneratedOnAddOrUpdate();
    }
}
