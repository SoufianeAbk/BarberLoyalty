using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Data
{
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ICurrentShop currentShop)
        : IdentityDbContext<ApplicationUser>(options)
    {
        // The shops and who runs them. These two are not filtered by shop: they are how the shop of
        // a request is found.
        public DbSet<Shop> Shops => Set<Shop>();

        public DbSet<ShopAdmin> ShopAdmins => Set<ShopAdmin>();

        // The barbershops waiting to be approved. They are no shops yet, so no ShopId.
        public DbSet<ShopRequest> ShopRequests => Set<ShopRequest>();

        // Everything below belongs to a shop (IShopData): a query only finds the rows of the current
        // shop.
        public DbSet<ShopCustomer> ShopCustomers => Set<ShopCustomer>();

        public DbSet<Visit> Visits => Set<Visit>();

        public DbSet<VisitToken> VisitTokens => Set<VisitToken>();

        public DbSet<PointAdjustment> PointAdjustments => Set<PointAdjustment>();

        public DbSet<Appointment> Appointments => Set<Appointment>();

        public DbSet<Barber> Barbers => Set<Barber>();

        public DbSet<BarberLeave> BarberLeaves => Set<BarberLeave>();

        public DbSet<PriceListItem> PriceListItems => Set<PriceListItem>();

        public DbSet<OpeningHours> OpeningHours => Set<OpeningHours>();

        public DbSet<ClosedDay> ClosedDays => Set<ClosedDay>();

        public DbSet<BookingSettings> BookingSettings => Set<BookingSettings>();

        // The shop that queries are about. Without one they find no shop data at all. EF Core reads
        // this again for every query, from the context that runs it.
        private int? CurrentShopId => currentShop.ShopId;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<ShopAdmin>(admin =>
            {
                admin.HasKey(a => new { a.ShopId, a.NormalizedEmail });
                // Every request of someone who is signed in looks them up by address.
                admin.HasIndex(a => a.NormalizedEmail);
                admin.HasOne<Shop>()
                    .WithMany()
                    .HasForeignKey(a => a.ShopId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ShopRequest>(request =>
            {
                // One request per account: sending it again changes it.
                request.HasIndex(r => r.AccountId).IsUnique();

                // Deleting an account deletes its request.
                request.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(r => r.AccountId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<ShopCustomer>(member =>
            {
                // Not clustered: with the long id of an account, the key is just over the limit for that.
                member.HasKey(m => new { m.ShopId, m.CustomerId }).IsClustered(false);
                member.Property(m => m.CardVersion).IsConcurrencyToken();

                // Deleting a customer takes them out of every shop.
                member.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(m => m.CustomerId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<Visit>(visit =>
            {
                // At most one accepted scan per customer per shop per calendar day.
                visit.HasIndex(v => new { v.ShopId, v.CustomerId, v.Day }).IsUnique();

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

            builder.Entity<Barber>(barber =>
            {
                // Customers choose by name, so a shop uses each name once.
                barber.HasIndex(b => new { b.ShopId, b.Name }).IsUnique();
            });

            builder.Entity<BarberLeave>(leave =>
            {
                // With the shop in the key, so that it can only be about a barber of its own shop.
                leave.HasOne<Barber>()
                    .WithMany()
                    .HasForeignKey(l => new { l.ShopId, l.BarberId })
                    .HasPrincipalKey(b => new { b.ShopId, b.Id })
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<PriceListItem>(item =>
            {
                // Customers find a price by its name, so a shop uses each name once.
                item.HasIndex(i => new { i.ShopId, i.Name }).IsUnique();
            });

            builder.Entity<Appointment>(appointment =>
            {
                // A time can be taken once in the agenda of each barber. No filter, so that in a
                // shop without barbers the one agenda it has takes a time once too.
                appointment.HasIndex(a => new { a.ShopId, a.Day, a.StartsAt, a.BarberId })
                    .IsUnique()
                    .HasFilter(null);

                // And a customer has one appointment at a time in a shop, whoever it is with.
                appointment.HasIndex(a => new { a.ShopId, a.CustomerId, a.Day, a.StartsAt })
                    .IsUnique()
                    .HasFilter("[CustomerId] IS NOT NULL");

                // A barber of this shop. Their appointments are dealt with before they are removed.
                appointment.HasOne<Barber>()
                    .WithMany()
                    .HasForeignKey(a => new { a.ShopId, a.BarberId })
                    .HasPrincipalKey(b => new { b.ShopId, b.Id })
                    .OnDelete(DeleteBehavior.Restrict);

                // Deleting a customer deletes their appointments. It must not leave them behind
                // as times that the shop keeps for itself.
                appointment.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(a => a.CustomerId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<OpeningHours>(hours =>
            {
                hours.HasKey(h => new { h.ShopId, h.Day });
                hours.Property(h => h.Day).ValueGeneratedNever();
            });

            builder.Entity<ClosedDay>(closed =>
            {
                closed.HasKey(c => new { c.ShopId, c.Day });
                closed.Property(c => c.Day).ValueGeneratedNever();
            });

            builder.Entity<BookingSettings>(settings =>
            {
                settings.HasKey(s => s.ShopId);
                settings.Property(s => s.ShopId).ValueGeneratedNever();
            });

            BelongsToAShop<ShopCustomer>(builder);
            BelongsToAShop<Visit>(builder);
            BelongsToAShop<VisitToken>(builder);
            BelongsToAShop<PointAdjustment>(builder);
            BelongsToAShop<Appointment>(builder);
            BelongsToAShop<Barber>(builder);
            BelongsToAShop<BarberLeave>(builder);
            BelongsToAShop<PriceListItem>(builder);
            BelongsToAShop<OpeningHours>(builder);
            BelongsToAShop<ClosedDay>(builder);
            BelongsToAShop<BookingSettings>(builder);
        }

        // A row of a shop: the shop cannot be deleted while it has any, and queries only find it
        // when its shop is the current one. Code that has to look at every shop says so with
        // IgnoreQueryFilters() and why.
        private void BelongsToAShop<T>(ModelBuilder builder) where T : class, IShopData
        {
            builder.Entity<T>()
                .HasOne<Shop>()
                .WithMany()
                .HasForeignKey(nameof(IShopData.ShopId))
                .OnDelete(DeleteBehavior.Restrict);
            builder.Entity<T>().HasQueryFilter(row => row.ShopId == CurrentShopId);
        }
    }
}
