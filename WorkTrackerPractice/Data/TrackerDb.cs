using Microsoft.EntityFrameworkCore;
using WorkTrackerPractice.Models;

namespace WorkTrackerPractice.Data;

// DbContext 是 EF Core 与数据库之间的一次工作会话。
public sealed class TrackerDb(DbContextOptions<TrackerDb> options)
    : DbContext(options)
{
    public DbSet<WorkItemEntity> WorkItems => Set<WorkItemEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkItemEntity>(entity =>
        {
            entity.ToTable("WorkItems");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Title)
                .HasMaxLength(120)
                .IsRequired();
            entity.Property(item => item.Status)
                .HasMaxLength(20)
                .IsRequired();
        });
    }
}
