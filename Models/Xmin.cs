using CrdbEfConcurrency.Plumbing;
using Microsoft.EntityFrameworkCore;

namespace CrdbEfConcurrency.Models;

public class XminProduct
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
}

public class XminContext : DbContext
{
    public DbSet<XminProduct> Products => Set<XminProduct>();
    protected override void OnConfiguring(DbContextOptionsBuilder b) => Db.Configure(b);
    protected override void OnModelCreating(ModelBuilder mb)
    {
        var e = mb.Entity<XminProduct>();
        e.ToTable("xmin_product");
        e.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(p => p.Name).HasColumnName("name");
        e.Property(p => p.Price).HasColumnName("price");

        // Npgsql <= 8 spelled this UseXminAsConcurrencyToken(); that helper is gone
        // in Npgsql 10. Both forms emit RETURNING xmin, so both break identically.
        e.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();
    }
}
