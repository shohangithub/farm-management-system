using Farm360.Application.Common.Interfaces;
using Farm360.Domain.Interfaces.Repositories;
using Farm360.Domain.Livestock.Repositories;
using Farm360.Domain.Tenancy.Repositories;
using Farm360.Domain.Identity.Repositories;
using Farm360.Persistence.Context;
using Farm360.Persistence.Interceptors;
using Farm360.Persistence.Permissions;
using Farm360.Persistence.Queries;
using Farm360.Persistence.Repositories;
using Farm360.Persistence.Repositories.Livestock;
using Farm360.Persistence.Repositories.MasterData;
using Farm360.Persistence.Repositories.Health;
using Farm360.Domain.Health.Interfaces.Repositories;
using Farm360.Domain.MasterData.Repositories;
using Farm360.Domain.Organizations.Repositories;
using Farm360.Persistence.Repositories.Organizations;
using Farm360.Domain.Farms.Repositories;
using Farm360.Persistence.Repositories.Farms;
using Farm360.Persistence.Repositories.Tenancy;
using Farm360.Persistence.Repositories.Identity;
using Farm360.Persistence.Seed;
using Farm360.Persistence.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Farm360.Domain.Feeding.Interfaces.Repositories;
using Farm360.Persistence.Repositories.Feeding;

namespace Farm360.Persistence.DependencyInjection;

/// <summary>
/// Persistence layer DI registration.
/// Called from Farm360.Api → Program.cs
/// </summary>
public static class PersistenceServiceExtensions
{
    public static IServiceCollection AddPersistenceServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddScoped<AuditSaveChangesInterceptor>();

        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection not found.");

        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
                sqlOptions.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
            });

            var interceptor = sp.GetRequiredService<AuditSaveChangesInterceptor>();
            options.AddInterceptors(interceptor);
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddSingleton<IFarmTimeZoneSource, FarmTimeZoneSource>(); // zone ids for IFarmClock
        services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
        
        // Register Queries
        services.AddScoped<Farm360.Application.Analytics.Queries.IAnalyticsQueryService, AnalyticsQueryService>();
        services.AddScoped<Farm360.Application.Finance.Services.ILivestockCarriedCostSource, Farm360.Persistence.Queries.LivestockCarriedCostSource>();
        services.AddScoped<Farm360.Application.Livestock.Queries.IAnimalListQueries, Farm360.Persistence.Queries.AnimalListQueries>();
        services.AddScoped<Farm360.Application.Livestock.Queries.IAnimalLocationNames, Farm360.Persistence.Queries.AnimalLocationNames>();
        services.AddScoped<Farm360.Application.Livestock.Queries.IAnimalTagNames, Farm360.Persistence.Queries.AnimalTagNames>();
        services.AddScoped<Farm360.Application.Analytics.Queries.IHealthTrendSource, Farm360.Persistence.Queries.HealthTrendSource>();
        services.AddScoped<Farm360.Application.Health.Tasks.IHealthTaskSource, Farm360.Persistence.Queries.HealthTaskSource>();
        services.AddScoped<Farm360.Application.Health.Withdrawals.IWithdrawalRecordSource, Farm360.Persistence.Queries.WithdrawalRecordSource>();
        services.AddScoped<Farm360.Application.InAppNotifications.INotificationStore, Farm360.Persistence.Queries.NotificationStore>();
        services.AddScoped<Farm360.Application.InAppNotifications.IHealthReminderRecipients, Farm360.Persistence.Queries.HealthReminderRecipients>();

        // ── Permission service (Redis-cached, DB-backed) ──────────────────────
        services.AddScoped<IPermissionService, PermissionService>();

        // ── Livestock repositories ──────────────────────────────────────────────
        services.AddScoped<IAnimalRepository, AnimalRepository>();
        services.AddScoped<IAnimalBatchRepository, AnimalBatchRepository>();
        services.AddScoped<IBreedRepository, BreedRepository>();

        // ── Health repositories ─────────────────────────────────────────────────
        services.AddScoped<IVaccinationRepository, VaccinationRepository>();
        services.AddScoped<IMedicalTreatmentRepository, MedicalTreatmentRepository>();
        services.AddScoped<IDiseaseIncidentRepository, DiseaseIncidentRepository>();
        services.AddScoped<IMortalityRecordRepository, MortalityRecordRepository>();
        services.AddScoped<IVetVisitRepository, VetVisitRepository>();
        services.AddScoped<IHealthDashboardRepository, HealthDashboardRepository>();

        // ── Feeding repositories ────────────────────────────────────────────────
        services.AddScoped<IFeedIngredientRepository, FeedIngredientRepository>();
        services.AddScoped<IFeedFormulaRepository, FeedFormulaRepository>();
        services.AddScoped<IFeedingScheduleRepository, FeedingScheduleRepository>();
        services.AddScoped<IFeedConsumptionLogRepository, FeedConsumptionLogRepository>();
        services.AddScoped<IFeedingRuleSetRepository, FeedingRuleSetRepository>();
        services.AddScoped<IAnimalFeedingPlanRepository, AnimalFeedingPlanRepository>();
        services.AddScoped<IDailyFeedingEntryRepository, DailyFeedingEntryRepository>();
        services.AddScoped<IFeedingReconciliationRepository, FeedingReconciliationRepository>();

        // ── Inventory repositories ──────────────────────────────────────────────
        services.AddScoped<Farm360.Domain.Inventory.Interfaces.Repositories.IInventoryItemRepository, Farm360.Persistence.Repositories.Inventory.InventoryItemRepository>();
        services.AddScoped<Farm360.Domain.Inventory.Interfaces.Repositories.ISupplierRepository, Farm360.Persistence.Repositories.Inventory.SupplierRepository>();
        services.AddScoped<Farm360.Domain.Inventory.Interfaces.Repositories.IStockTransactionRepository, Farm360.Persistence.Repositories.Inventory.StockTransactionRepository>();
        services.AddScoped<Farm360.Domain.Inventory.Interfaces.Repositories.IPurchaseOrderRepository, Farm360.Persistence.Repositories.Inventory.PurchaseOrderRepository>();
        services.AddScoped<Farm360.Domain.Inventory.Interfaces.Repositories.IPurchaseReturnRepository, Farm360.Persistence.Repositories.Inventory.PurchaseReturnRepository>();
        services.AddScoped<Farm360.Domain.Inventory.Interfaces.Repositories.IConsumableUsagePlanRepository, Farm360.Persistence.Repositories.Inventory.ConsumableUsagePlanRepository>();
        services.AddScoped<Farm360.Domain.Inventory.Interfaces.Repositories.IDailyConsumableEntryRepository, Farm360.Persistence.Repositories.Inventory.DailyConsumableEntryRepository>();
        services.AddScoped<Farm360.Domain.Inventory.Interfaces.Repositories.IMeasureUnitRepository, Farm360.Persistence.Repositories.Inventory.MeasureUnitRepository>();

        // ── Intelligence repositories ───────────────────────────────────────────
        services.AddScoped<Farm360.Domain.Intelligence.Interfaces.Repositories.IInsightRepository, Farm360.Persistence.Repositories.Intelligence.InsightRepository>();
        services.AddScoped<Farm360.Domain.Intelligence.Repositories.IProjectionScenarioRepository, Farm360.Persistence.Repositories.Intelligence.ProjectionScenarioRepository>();
        
        // ── Dashboard repositories ──────────────────────────────────────────────
        services.AddScoped<Farm360.Domain.Dashboard.Interfaces.IExecutiveDashboardRepository, Farm360.Persistence.Repositories.Dashboard.ExecutiveDashboardRepository>();
        services.AddScoped<Farm360.Domain.Dashboard.Interfaces.IFarmSetupStatusRepository, Farm360.Persistence.Repositories.Dashboard.FarmSetupStatusRepository>();

        // ── Finance repositories ──────────────────────────────────────────────
        services.AddScoped<Farm360.Application.Finance.Repositories.IFinancialTransactionRepository, Farm360.Persistence.Repositories.Finance.FinancialTransactionRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.IAnimalCostLedgerRepository, Farm360.Persistence.Repositories.Finance.AnimalCostLedgerRepository>();
        services.AddScoped<Farm360.Domain.Reporting.IReportRunRepository, Farm360.Persistence.Repositories.Reporting.ReportRunRepository>();
        services.AddScoped<Farm360.Domain.Feeding.Interfaces.Repositories.IAnimalFeedAllocationRepository, Farm360.Persistence.Repositories.Feeding.AnimalFeedAllocationRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.IAnimalOverheadAllocationRepository, Farm360.Persistence.Repositories.Finance.AnimalOverheadAllocationRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.ILoanRecordRepository, Farm360.Persistence.Repositories.Finance.LoanRecordRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.ITradeBillRepository, Farm360.Persistence.Repositories.Finance.TradeBillRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.IFarmAccountingSettingsRepository, Farm360.Persistence.Repositories.Finance.FarmAccountingSettingsRepository>();
        services.AddScoped<Farm360.Domain.BusinessRules.ITenantBusinessSettingsRepository, Farm360.Persistence.Repositories.BusinessRules.TenantBusinessSettingsRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.IBalanceSheetEntryRepository, Farm360.Persistence.Repositories.Finance.BalanceSheetEntryRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.IFixedAssetRepository, Farm360.Persistence.Repositories.Finance.FixedAssetRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.IInvestorRepository, Farm360.Persistence.Repositories.Finance.InvestorRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.IMoneyAccountRepository, Farm360.Persistence.Repositories.Finance.MoneyAccountRepository>();
        services.AddScoped<Farm360.Domain.Finance.Interfaces.IFarmShareRepository, Farm360.Persistence.Repositories.Finance.FarmShareRepository>();

        // ── Farm repositories ───────────────────────────────────────────
        services.AddScoped<IFarmRepository, FarmRepository>();
        services.AddScoped<IShedRepository, ShedRepository>();
        services.AddScoped<IPenRepository, PenRepository>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IBranchRepository, BranchRepository>();

        // ── Master Data repositories ────────────────────────────────────
        services.AddScoped<IMasterDataRepository, MasterDataRepository>();
        services.AddScoped<ILocationRepository, LocationRepository>();

        // ── Tenancy & Identity repositories ──────────────────────────────
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<ITenantSubscriptionRepository, TenantSubscriptionRepository>();
        services.AddScoped<ITenantUserRepository, TenantUserRepository>();
        services.AddScoped<Farm360.Domain.Identity.Repositories.IInvitationRepository, Farm360.Persistence.Repositories.Identity.InvitationRepository>();
        services.AddScoped<Farm360.Domain.Identity.Repositories.IRoleRepository, Farm360.Persistence.Repositories.Identity.RoleRepository>();

        // ── Cross-cutting services ────────────────────────────────────────────
        services.AddScoped<TenantMembershipService>();
        services.AddScoped<ITenantMembershipService>(sp => sp.GetRequiredService<TenantMembershipService>());
        services.AddScoped<IFarmAccessService, FarmAccessService>();
        services.AddScoped<Farm360.Application.Demo.IDemoTenantStore, DemoTenantStore>();

        // ── Data Seeder (transient — runs once at startup) ────────────────────
        services.AddTransient<DataSeeder>();

        return services;
    }
}
