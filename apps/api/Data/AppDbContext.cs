using Microsoft.EntityFrameworkCore;

namespace ConsultaNotas.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Consultation> Consultations => Set<Consultation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(x => x.Email).IsUnique();
        modelBuilder.Entity<Client>().HasIndex(x => x.Document).IsUnique();
        modelBuilder.Entity<Consultation>().HasIndex(x => new { x.UserId, x.CreatedAt });
        modelBuilder.Entity<Consultation>().Property(x => x.AccessKeyLast4).HasMaxLength(4);
        modelBuilder.Entity<Consultation>().Property(x => x.StatusCode).HasMaxLength(10);
        modelBuilder.Entity<Consultation>().Property(x => x.Reason).HasMaxLength(500);
    }
}

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Email { get; set; }
    public required string PasswordHash { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Client
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Document { get; set; }
    public required string LegalName { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Consultation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required Guid UserId { get; set; }
    public required Guid ClientId { get; set; }
    public required string AccessKeyLast4 { get; set; }
    public required string StatusCode { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
