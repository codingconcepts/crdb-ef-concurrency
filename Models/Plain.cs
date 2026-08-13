using CrdbEfConcurrency.Plumbing;
using Microsoft.EntityFrameworkCore;

namespace CrdbEfConcurrency.Models;

public class PlainProduct
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
}

public class PlainContext : DbContext
{
    public DbSet<PlainProduct> Products => Set<PlainProduct>();
    protected override void OnConfiguring(DbContextOptionsBuilder b) => Db.Configure(b);
    protected override void OnModelCreating(ModelBuilder mb)
    {
        var e = mb.Entity<PlainProduct>();
        e.ToTable("plain_product");
        e.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(p => p.Name).HasColumnName("name");
        e.Property(p => p.Price).HasColumnName("price");
    }
}
