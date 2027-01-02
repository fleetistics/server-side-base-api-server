using db_model.Map;
using exs.dbContextCommons;
using exs.notifications_database;
using Microsoft.EntityFrameworkCore;

namespace mf.aiApi.mainDatabase.DatabaseContext
{
	public partial class MainDatabaseContext : BaseDatabaseContext
	{
		public MainDatabaseContext(DbContextOptions options) : base(options) { }

		protected override void OnModelCreating(ModelBuilder modelBuilder)
		{
			base.OnModelCreating(modelBuilder);

			// BaseDatabaseContext makes every LatestUpdate an optimistic-lock token. These two rows are rewritten by the feeders
			// (raw upserts) and the API at the same time, so a concurrent trigger update must not fail an EF save: the column stays
			// DB-generated (DEFAULT now() + trigger) but is not checked. Must run after the base call, which sets the token.
			modelBuilder.Entity<GpsDeviceMapState>().Property(e => e.LatestUpdate).IsConcurrencyToken(false);
			modelBuilder.Entity<GpsDeviceStateData>().Property(e => e.LatestUpdate).IsConcurrencyToken(false);
		}

		protected override void createModel(ModelBuilder modelBuilder)
		{
			NotificationsModelBuilder.CreateModel(modelBuilder);
			createUserModel(modelBuilder);
			createMediaModel(modelBuilder);
			createLogModel(modelBuilder);
			createTranslationModel(modelBuilder);
			createGpsModel(modelBuilder);
			createMapModel(modelBuilder);
			createFleetModel(modelBuilder);
			createTeamModel(modelBuilder);
			createMessageModel(modelBuilder);
			createCompaniesModel(modelBuilder);
			createContactsModel(modelBuilder);
			createAuthModel(modelBuilder);
			createAppStructureModel(modelBuilder);
			createMissionsModel(modelBuilder);
			createMapIconsModel(modelBuilder);
			createMapWeatherModel(modelBuilder);
			createOrgStructureModel(modelBuilder);
			createAssetsModel(modelBuilder);
			createCompanyManagementModel(modelBuilder);
			createAccountManagementModel(modelBuilder);
			createBillingManagementModel(modelBuilder);
			createSalesManagementModel(modelBuilder);
			createAiAssistanceModel(modelBuilder);
			createMfaModel(modelBuilder);
			createPortalAdminDocumentationModel(modelBuilder);
			createTrainingModel(modelBuilder);
			createTrainingAssignmentsModel(modelBuilder);
			createInventoryModel(modelBuilder);
			createJobsModel(modelBuilder);
			createWeatherAlertsModel(modelBuilder);
			createGeocodingModel(modelBuilder);
			createAuditLogsModel(modelBuilder);
			createAiDevelopmentModel(modelBuilder);
			createAppDevelopmentModel(modelBuilder);
			createFleetManagementModel(modelBuilder);
			createFormBuilderModel(modelBuilder);
			createTimeOffModel(modelBuilder);
			createKioskModel(modelBuilder);
			createSupportCasesModel(modelBuilder);
			createScheduledReportsModel(modelBuilder);
			createDashboardModel(modelBuilder);
			createHomeModel(modelBuilder);
			createMediaViewerModel(modelBuilder);
			createFieldAppModel(modelBuilder);
			createRoadsideModel(modelBuilder);
			createCitizenManagerModel(modelBuilder);
			createRideshareModel(modelBuilder);
			createCompanySettingsModel(modelBuilder);
			createSignupReviewModel(modelBuilder);
			createDemoAccountsModel(modelBuilder);
			createCustomerNoticesModel(modelBuilder);
			createNotificationsModel(modelBuilder);
			createCompanyModulesModel(modelBuilder);
			createSecurityModel(modelBuilder);
		}
	}
}
