using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Data
{
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : IdentityDbContext<ApplicationUser>(options)
    {
        public DbSet<Visit> Visits => Set<Visit>();

        public DbSet<VisitToken> VisitTokens => Set<VisitToken>();

        public DbSet<PointAdjustment> PointAdjustments => Set<PointAdjustment>();

        public DbSet<Appointment> Appointments => Set<Appointment>();

        public DbSet<OpeningHours> OpeningHours => Set<OpeningHours>();

        public DbSet<ClosedDay> ClosedDays => Set<ClosedDay>();

        public DbSet<BookingSettings> BookingSettings => Set<BookingSettings>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<Visit>(visit =>
            {
                // At most one accepted scan per customer per calendar day.
                visit.HasIndex(v => new { v.CustomerId, v.Day }).IsUnique();

                // Deleting a customer deletes their visits.
                visit.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(v => v.CustomerId)
                    .OnDelete(DeleteBehavior.Cascade);

                // One visit per code: this relation gets a unique index.
                visit.HasOne<VisitToken>()
                    .WithOne()
                    .HasForeignKey<Visit>(v => v.VisitTokenId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<VisitToken>(token =>
            {
                token.Property(t => t.Code).HasMaxLength(26);
                token.Property(t => t.BackupCode).HasMaxLength(6);
                token.Property(t => t.UsedAt).IsConcurrencyToken();
                token.HasIndex(t => t.Code).IsUnique();
                token.HasIndex(t => t.BackupCode);
            });

            builder.Entity<PointAdjustment>(adjustment =>
            {
                adjustment.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(a => a.CustomerId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<Appointment>(appointment =>
            {
                // One barber: a time can be taken once.
                appointment.HasIndex(a => new { a.Day, a.StartsAt }).IsUnique();

                // Deleting a customer deletes their appointments. It must not leave them behind
                // as times that the shop keeps for itself.
                appointment.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(a => a.CustomerId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<OpeningHours>(hours =>
            {
                hours.HasKey(h => h.Day);
                hours.Property(h => h.Day).ValueGeneratedNever();
            });

            builder.Entity<ClosedDay>(closed =>
            {
                closed.HasKey(c => c.Day);
                closed.Property(c => c.Day).ValueGeneratedNever();
            });

            builder.Entity<BookingSettings>(settings => settings.Property(s => s.Id).ValueGeneratedNever());
        }
    }
}
