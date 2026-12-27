using api_server.Auth;
using api_server.Controllers.Log;
using api_server.Controllers.Fleet.Services;
using api_server.Medias;
using api_server.Controllers.Teams;
using api_server.Missions;
using api_server.Controllers.Teams.Services;
using api_server.Controllers.Translations;
using api_server.Users;
using api_server.Idempotency;
using api_server.Service;
using api_server.Services.Feeders;
using exs.dbContextCommons;
using exs.Geocoding;
using mf.aiApi.mainDatabase.DatabaseContext;
using exs.notifications_service;
using exs.notifications_service.Sender;
using exs.notifications_service.Templates;

namespace api_server.core
{
	public static class DiHelper
	{
		public static void RegisterServices(IServiceCollection services, IConfiguration configuration)
		{
			services
				.AddDbServices<MainDatabaseContext>(configuration)
				.AddNotificationSender(configuration)
				// Only used when NotificationService:FcmTransport is "Sender"; user_session is where this host keeps devices.
				.AddUserSessionFcmHooks()
				// Only used when NotificationService:EmailTransport is "Sender"; the address is the one on the user record.
				.AddEmailDestinationResolver<api_server.Services.Notifications.UserEmailDestinationResolver>()
				// The ITemplateModel classes of this assembly (ResetPasswordData, ...), whose wording is read from notification_template.
				.AddNotificationTemplates([typeof(api_server.Services.Notifications.ResetPasswordData).Assembly], configuration)
				.Configure<MediaSettings>(configuration.GetSection("Media"))
				.Configure<ClientLogRetentionOptions>(configuration.GetSection("ClientLog"))
				.Configure<AuthOptions>(configuration.GetSection("Auth"))
				.Configure<api_server.Mfa.MfaOptions>(configuration.GetSection("Mfa"))
				.AddScoped<api_server.Mfa.IMfaCodeSender, api_server.Mfa.MfaCodeSender>()
				.AddScoped<api_server.Mfa.MfaEventLog>()
				.AddScoped<api_server.Mfa.TrustedDeviceService>()
				.AddScoped<api_server.Mfa.MfaChallengeService>()
				.Configure<api_server.WeatherAlerts.WeatherAlertsOptions>(configuration.GetSection("WeatherAlerts"))
				.AddScoped<api_server.WeatherAlerts.IWeatherAlertInboxService, api_server.WeatherAlerts.WeatherAlertInboxService>()
				.AddScoped<api_server.WeatherAlerts.IWeatherAlertQueryService, api_server.WeatherAlerts.WeatherAlertQueryService>()
				.AddSingleton<api_server.WeatherAlerts.WeatherAlertStatusCache>()
				.AddScoped<api_server.WeatherAlerts.IWeatherAlertStatusService, api_server.WeatherAlerts.WeatherAlertStatusService>()
				.Configure<api_server.Controllers.Fleet.Services.FuelEconomyOptions>(configuration.GetSection("FuelEconomy"))
				.AddScoped<api_server.Controllers.Fleet.Services.IFuelEconomyService, api_server.Controllers.Fleet.Services.FuelEconomyService>()
				.AddSingleton<PasswordHasher>()
				.AddSingleton(TimeProvider.System)
				.AddSingleton<LoginThrottle>()
				.AddScoped<IPasswordResetKeySender, NoDeliveryPasswordResetKeySender>()
				.AddScoped<AuthService>()
				.AddScoped<ISecuritySettingsService, SecuritySettingsService>()
				.AddScoped<api_server.Companies.ICompanyAdminService, api_server.Companies.CompanyAdminService>()
				.Configure<api_server.Controllers.Join.JoinOptions>(configuration.GetSection("Join"))
				.AddSingleton<api_server.Controllers.Join.JoinCodes>()
				.AddSingleton<api_server.Controllers.Join.JoinAttemptThrottle>()
				.AddScoped<api_server.Controllers.Contacts.Services.IContactsService, api_server.Controllers.Contacts.Services.ContactsService>()
				.AddScoped<api_server.Controllers.Contacts.Services.IActivitiesService, api_server.Controllers.Contacts.Services.ActivitiesService>()
				.AddScoped<api_server.Controllers.Contacts.Services.IContactMessagesService, api_server.Controllers.Contacts.Services.ContactMessagesService>()
				.AddScoped<api_server.Messages.IUserMessagesService, api_server.Messages.UserMessagesService>()
				.AddScoped<api_server.Controllers.Join.Services.ICompanyJoinService, api_server.Controllers.Join.Services.CompanyJoinService>()
				.AddScoped<api_server.Controllers.Join.Services.IJoinAcceptService, api_server.Controllers.Join.Services.JoinAcceptService>()
				.AddScoped<IMediaStorage, MediaStorageService>()
				.AddScoped<IMediaInboundProcessor, MediaInboundProcessor>()
				.AddScoped<IUserService, UserService>()
				.AddScoped<IUserLocationPrivacyService, UserLocationPrivacyService>()
				.AddScoped<IUserSettingsService, UserSettingsService>()
				.AddScoped<IUserEmergencyAlertService, UserEmergencyAlertService>()
				.AddScoped<api_server.Messages.IMissionMessageService, api_server.Messages.MissionMessageService>()
				.AddScoped<IUserCurrentContextService, UserCurrentContextService>()
				.AddScoped<api_server.Controllers.Menu.Services.IMenuService, api_server.Controllers.Menu.Services.MenuService>()
				.AddScoped<api_server.Controllers.Pages.Services.IApplicationPagesService, api_server.Controllers.Pages.Services.ApplicationPagesService>()
				.AddScoped<api_server.Controllers.MenuEditor.Services.IMenuEditorService, api_server.Controllers.MenuEditor.Services.MenuEditorService>()
				.AddScoped<api_server.Controllers.Roles.Services.IRoleMenuPermissionsService, api_server.Controllers.Roles.Services.RoleMenuPermissionsService>()
				.AddScoped<api_server.Controllers.Roles.Services.IRoleAdminService, api_server.Controllers.Roles.Services.RoleAdminService>()
				.AddScoped<ITeamService, TeamService>()
				.AddScoped<api_server.Missions.IMissionService, api_server.Missions.MissionService>()
				.AddScoped<api_server.Missions.IMissionContextService, api_server.Missions.MissionContextService>()
				.AddScoped<api_server.CompanyMap.ICompanyMapContextService, api_server.CompanyMap.CompanyMapContextService>()
				.AddScoped<api_server.CompanyMap.ICompanyMapDetailsService, api_server.CompanyMap.CompanyMapDetailsService>()
				.Configure<api_server.MapIcons.MapIconsOptions>(options =>
				{
					configuration.GetSection("MapIcons").Bind(options);
					options.Folder = api_server.MapIcons.MapIconsOptions.Resolve(options.Folder, configuration["Media:UploadFolder"]);
				})
				.AddSingleton<api_server.MapIcons.MapIconFileUrls>()
				.AddSingleton<api_server.MapIcons.ISvgIconSanitizer, api_server.MapIcons.SvgIconSanitizer>()
				.AddSingleton<api_server.MapIcons.IMapIconFileStore, api_server.MapIcons.FolderMapIconFileStore>()
				.AddScoped<api_server.MapIcons.IMapIconPackImporter, api_server.MapIcons.MapIconPackImporter>()
				.AddSingleton<api_server.MapIcons.IMapIconPortalOwner, api_server.MapIcons.MapIconPortalOwner>()
				.AddScoped<api_server.MapIcons.IMapIconLibraryService, api_server.MapIcons.MapIconLibraryService>()
				.AddScoped<api_server.MapIcons.IMapIconDefaultsSeeder, api_server.MapIcons.MapIconDefaultsSeeder>()
				.AddScoped<api_server.MapIcons.IMapIconAssignmentService, api_server.MapIcons.MapIconAssignmentService>()
				.AddScoped<api_server.MapIcons.IMapIconConfigService, api_server.MapIcons.MapIconConfigService>()
				.AddScoped<api_server.MapIcons.IMapIconChangeLogService, api_server.MapIcons.MapIconChangeLogService>()
				.AddScoped<api_server.Missions.IUserFavoriteService, api_server.Missions.UserFavoriteService>()
				.AddSingleton<api_server.Missions.MissionContextStore>()
				.AddSingleton<api_server.Missions.IMissionContextStore>(sp => sp.GetRequiredService<api_server.Missions.MissionContextStore>())
				.AddHostedService(sp => sp.GetRequiredService<api_server.Missions.MissionContextStore>())
				//.AddScoped<ITeamContextService, TeamContextService>()
				.AddScoped<ITranslationService, TranslationService>()
				.AddScoped<api_server.FleetManagement.IFleetDevicesService, api_server.FleetManagement.FleetDevicesService>()
				.AddScoped<api_server.FleetManagement.IFleetFuelService, api_server.FleetManagement.FleetFuelService>()
				.AddScoped<api_server.FleetManagement.IFleetGroupsService, api_server.FleetManagement.FleetGroupsService>()
				.AddScoped<api_server.FleetManagement.IGeofencesService, api_server.FleetManagement.GeofencesService>()
				.AddHostedService<api_server.FleetManagement.GeofenceDetector>()
				.AddScoped<api_server.FleetManagement.IWorkOrdersService, api_server.FleetManagement.WorkOrdersService>()
				.AddScoped<api_server.FleetManagement.IServiceSchedulesService, api_server.FleetManagement.ServiceSchedulesService>()
				.AddScoped<api_server.FleetManagement.IMaintenanceService, api_server.FleetManagement.MaintenanceService>()
				.Configure<api_server.FleetManagement.WorkOrderPhotoOptions>(configuration.GetSection("WorkOrders"))
				.AddSingleton<api_server.FleetManagement.IWorkOrderPhotoStore, api_server.FleetManagement.FolderWorkOrderPhotoStore>()
				.AddSingleton<api_server.FleetManagement.IWorkOrderPhotoProcessor, api_server.FleetManagement.WorkOrderPhotoProcessor>()
				.AddScoped<api_server.FleetManagement.IWorkOrderPhotosService, api_server.FleetManagement.WorkOrderPhotosService>()
				.Configure<api_server.FleetManagement.IncidentFileOptions>(configuration.GetSection("Incidents"))
				.AddSingleton<api_server.FleetManagement.IIncidentFileStore, api_server.FleetManagement.FolderIncidentFileStore>()
				.AddScoped<api_server.FleetManagement.IIncidentsService, api_server.FleetManagement.IncidentsService>()
				.AddScoped<api_server.FleetManagement.IIncidentFilesService, api_server.FleetManagement.IncidentFilesService>()
				.AddScoped<api_server.FleetManagement.IIncidentSharesService, api_server.FleetManagement.IncidentSharesService>()
				.AddScoped<api_server.FleetManagement.IExpensesService, api_server.FleetManagement.ExpensesService>()
				.AddScoped<api_server.FleetManagement.IExpenseFilesService, api_server.FleetManagement.ExpenseFilesService>()
				.AddScoped<api_server.TimeOff.ITimeOffService, api_server.TimeOff.TimeOffService>()
				.AddScoped<api_server.Kiosk.IKioskService, api_server.Kiosk.KioskService>()
				.AddScoped<api_server.Kiosk.IKioskRecordsService, api_server.Kiosk.KioskRecordsService>()
				.AddScoped<api_server.SupportCases.ISupportCasesService, api_server.SupportCases.SupportCasesService>()
				.AddScoped<api_server.SupportCases.ISupportCaseWriteService, api_server.SupportCases.SupportCaseWriteService>()
				.AddScoped<api_server.SupportCases.ISupportCaseFilesService, api_server.SupportCases.SupportCaseFilesService>()
				.AddScoped<api_server.SupportCases.ISupportCaseAdminService, api_server.SupportCases.SupportCaseAdminService>()
				.AddScoped<api_server.ScheduledReports.IScheduledReportsService, api_server.ScheduledReports.ScheduledReportsService>()
				.AddScoped<api_server.ScheduledReports.IReportCsvService, api_server.ScheduledReports.ReportCsvService>()
				.AddScoped<api_server.ScheduledReports.ReportDelivery>()
				.AddScoped<api_server.Security.ISecurityService, api_server.Security.SecurityService>()
				.AddScoped<api_server.AccountAccess.IAccountAccessService, api_server.AccountAccess.AccountAccessService>()
				.AddScoped<api_server.FormBuilder.IFormsService, api_server.FormBuilder.FormsService>()
				.AddScoped<api_server.FormBuilder.IFormLogosService, api_server.FormBuilder.FormLogosService>()
				.AddSingleton<api_server.FormBuilder.IFormLogoProcessor, api_server.FormBuilder.FormLogoProcessor>()
				.AddScoped<api_server.FleetManagement.IFuelTransactionsService, api_server.FleetManagement.FuelTransactionsService>()
				.AddScoped<api_server.FleetManagement.IFuelImportService, api_server.FleetManagement.FuelImportService>()
				.AddScoped<api_server.CompanySettings.ICompanySettingsService, api_server.CompanySettings.CompanySettingsService>()
				.AddScoped<api_server.OrgStructure.IOrgUnitsService, api_server.OrgStructure.OrgUnitsService>()
				.AddScoped<api_server.OrgStructure.IOrgAssignmentsService, api_server.OrgStructure.OrgAssignmentsService>()
				.AddScoped<api_server.OrgAssets.IOrgAssetsService, api_server.OrgAssets.OrgAssetsService>()
				.AddScoped<api_server.OrgAssets.IOrgTransfersService, api_server.OrgAssets.OrgTransfersService>()
				.AddScoped<api_server.FleetAssets.IFleetAssetsService, api_server.FleetAssets.FleetAssetsService>()
				.AddScoped<api_server.Assets.IAssetsService, api_server.Assets.AssetsService>()
				.AddScoped<api_server.Assets.IAssetAccessoriesService, api_server.Assets.AssetAccessoriesService>()
				.AddScoped<api_server.Assets.IAssetWarrantiesService, api_server.Assets.AssetWarrantiesService>()
				.AddScoped<api_server.CompanyManagement.ICannedMessagesService, api_server.CompanyManagement.CannedMessagesService>()
				.AddScoped<api_server.CompanyManagement.ILinksService, api_server.CompanyManagement.LinksService>()
				.AddScoped<api_server.BillingManagement.IProductsService, api_server.BillingManagement.ProductsService>()
				.AddScoped<api_server.BillingManagement.ICatalogService, api_server.BillingManagement.CatalogService>()
				.AddScoped<api_server.BillingManagement.ITermsService, api_server.BillingManagement.TermsService>()
				.AddScoped<api_server.BillingManagement.IDiscountRuleService, api_server.BillingManagement.DiscountRuleService>()
				.AddScoped<api_server.BillingManagement.IDiscountsService, api_server.BillingManagement.DiscountsService>()
				.AddScoped<api_server.BillingManagement.ISalesQuotePricer, api_server.BillingManagement.SalesQuotePricer>()
				.AddScoped<api_server.BillingManagement.ISalesQuotesService, api_server.BillingManagement.SalesQuotesService>()
				.AddScoped<api_server.BillingManagement.IPurchaseSigningService, api_server.BillingManagement.PurchaseSigningService>()
				.AddScoped<api_server.BillingManagement.ISalesFulfilmentService, api_server.BillingManagement.SalesFulfilmentService>()
				.AddScoped<api_server.BillingManagement.IQuotesService, api_server.BillingManagement.QuotesService>()
				.AddScoped<api_server.BillingManagement.IDocumentNumberService, api_server.BillingManagement.DocumentNumberService>()
				.AddScoped<api_server.BillingManagement.IOrdersService, api_server.BillingManagement.OrdersService>()
				.AddScoped<api_server.BillingManagement.IQuickOrderService, api_server.BillingManagement.QuickOrderService>()
				.AddScoped<api_server.BillingManagement.IInvoicesService, api_server.BillingManagement.InvoicesService>()
				.AddScoped<api_server.BillingManagement.IInvoicePaymentsService, api_server.BillingManagement.InvoicePaymentsService>()
				.AddScoped<api_server.BillingManagement.IRecurringBillingService, api_server.BillingManagement.RecurringBillingService>()
				.AddScoped<api_server.BillingManagement.IStatementsService, api_server.BillingManagement.StatementsService>()
				.AddScoped<api_server.BillingManagement.IPurchasesService, api_server.BillingManagement.PurchasesService>()
				.AddScoped<api_server.SalesManagement.IPipelineService, api_server.SalesManagement.PipelineService>()
				.AddScoped<api_server.SalesManagement.IOpportunitiesService, api_server.SalesManagement.OpportunitiesService>()
				.AddScoped<api_server.SalesManagement.ISalesLookupsService, api_server.SalesManagement.SalesLookupsService>()
				.AddScoped<api_server.BillingManagement.IPurchaseInvoicesService, api_server.BillingManagement.PurchaseInvoicesService>()
				.AddScoped<api_server.BillingManagement.IPurchaseAccountService, api_server.BillingManagement.PurchaseAccountService>()
				.AddScoped<api_server.BillingManagement.IBillingDashboardService, api_server.BillingManagement.BillingDashboardService>()
				.AddScoped<api_server.BillingManagement.IPaymentIssuesService, api_server.BillingManagement.PaymentIssuesService>()
				.AddScoped<api_server.CompanyManagement.IKpiStandardsService, api_server.CompanyManagement.KpiStandardsService>()
				.AddScoped<api_server.CompanyBroadcasts.IBroadcastsService, api_server.CompanyBroadcasts.BroadcastsService>()
				.AddScoped<api_server.AccountManagement.ICompanyAccountsService, api_server.AccountManagement.CompanyAccountsService>()
				.AddScoped<api_server.PortalAdminDocumentation.IPortalAdminDocumentationService, api_server.PortalAdminDocumentation.PortalAdminDocumentationService>()
				.AddScoped<api_server.CustomerDocumentation.ICustomerDocumentationService, api_server.CustomerDocumentation.CustomerDocumentationService>()
				.AddScoped<api_server.Training.ITrainingAccess, api_server.Training.TrainingAccess>()
				.AddScoped<api_server.Training.ITrainingLearnerService, api_server.Training.TrainingLearnerService>()
				.AddScoped<api_server.Training.ITrainingDashboardService, api_server.Training.TrainingDashboardService>()
				.AddScoped<api_server.Training.ITrainingAdminService, api_server.Training.TrainingAdminService>()
				.AddScoped<api_server.Training.ITrainingAssignmentService, api_server.Training.TrainingAssignmentService>()
				.AddScoped<api_server.Inventory.IStockMovementService, api_server.Inventory.StockMovementService>()
				.AddScoped<api_server.Inventory.IStockService, api_server.Inventory.StockService>()
				.AddScoped<api_server.Inventory.IStockFilesService, api_server.Inventory.StockFilesService>()
				.AddScoped<api_server.Inventory.ICheckoutService, api_server.Inventory.CheckoutService>()
				.AddScoped<api_server.Inventory.IAssemblyService, api_server.Inventory.AssemblyService>()
				.AddScoped<api_server.Inventory.IVendorOrderService, api_server.Inventory.VendorOrderService>()
				.AddScoped<api_server.Jobs.IJobRequestService, api_server.Jobs.JobRequestService>()
				.AddScoped<api_server.Jobs.IJobService, api_server.Jobs.JobService>()
				.AddScoped<api_server.Jobs.IJobPeopleService, api_server.Jobs.JobPeopleService>()
				.AddScoped<api_server.Jobs.IJobQuoteService, api_server.Jobs.JobQuoteService>()
				.AddScoped<api_server.Jobs.IJobPaymentService, api_server.Jobs.JobPaymentService>()
				.AddScoped<api_server.Jobs.IJobProgressService, api_server.Jobs.JobProgressService>()
				.AddScoped<api_server.Jobs.IJobTaskService, api_server.Jobs.JobTaskService>()
				.AddScoped<api_server.Jobs.IJobDocumentService, api_server.Jobs.JobDocumentService>()
				.AddScoped<api_server.MediaViewer.IMediaViewerService, api_server.MediaViewer.MediaViewerService>()
				.AddScoped<api_server.FieldApp.IFieldAppDeviceService, api_server.FieldApp.FieldAppDeviceService>()
				.AddScoped<api_server.FieldApp.IFieldAppRecordService, api_server.FieldApp.FieldAppRecordService>()
				.AddScoped<api_server.FieldApp.IFieldAppSettingsService, api_server.FieldApp.FieldAppSettingsService>()
				.AddScoped<api_server.Roadside.IRoadsideService, api_server.Roadside.RoadsideService>()
				.AddScoped<api_server.Roadside.IRoadsideFilesService, api_server.Roadside.RoadsideFilesService>()
				.AddScoped<api_server.Roadside.IRoadsideLogService, api_server.Roadside.RoadsideLogService>()
				.AddScoped<api_server.Roadside.IRoadsideSettingsService, api_server.Roadside.RoadsideSettingsService>()
				.AddScoped<api_server.Roadside.RoadsideDelivery>()
				.AddScoped<api_server.Rideshare.IRideshareService, api_server.Rideshare.RideshareService>()
				.AddScoped<api_server.Rideshare.IRideshareReads, api_server.Rideshare.RideshareReads>()
				.AddScoped<api_server.Rideshare.IRideshareFilesService, api_server.Rideshare.RideshareFilesService>()
				.AddScoped<api_server.Rideshare.IRideshareSettingsService, api_server.Rideshare.RideshareSettingsService>()
				.AddScoped<api_server.Rideshare.RideshareDelivery>()
				.AddScoped<api_server.CitizenManager.ICitizenCaseService, api_server.CitizenManager.CitizenCaseService>()
				.AddScoped<api_server.CitizenManager.ICitizenFilesService, api_server.CitizenManager.CitizenFilesService>()
				.AddScoped<api_server.AuditLogs.IAuditLogService, api_server.AuditLogs.AuditLogService>()
				.AddScoped<api_server.DesignComponents.IDesignComponentsService, api_server.DesignComponents.DesignComponentsService>()
				.AddSingleton<MediaUrlResolver>()
				.AddSingleton<MediaPreviewService>()
				.AddSingleton<IMediaPreviewQueue>(sp => sp.GetRequiredService<MediaPreviewService>())
				.AddHostedService(sp => sp.GetRequiredService<MediaPreviewService>())
				.AddHostedService<ClientLogRetentionService>()
				.AddHostedService<api_server.Mfa.MfaCleanupService>()
				.AddHostedService<api_server.ScheduledReports.ScheduledReportWorker>()
				.AddHostedService<api_server.Roadside.RoadsideNoticeWorker>()
				.AddHostedService<api_server.Rideshare.RideshareNoticeWorker>()
				.AddSingleton<MobileGpsDeviceMapTrackService>()
                .AddSingleton<QrCodeBuilder>()
                .AddHostedService(sp => sp.GetRequiredService<MobileGpsDeviceMapTrackService>())
				.Configure<MockMissionMemberMoveOptions>(configuration.GetSection("MockMissionMembers"))
				.AddSingleton<MockMissionMemberMove>()
				.AddSingleton<IMockMissionMemberMove>(sp => sp.GetRequiredService<MockMissionMemberMove>())
				.AddHostedService(sp => sp.GetRequiredService<MockMissionMemberMove>())
				// Tells the feeders which company's map is being watched (best effort; off unless Feeders:Heartbeat:BaseUrl is set).
				.AddFeederHeartbeat(configuration)
				.AddMemoryCache()
				.AddSingleton<IdempotencyStore>()
				// AI assistants, shared part (BusinessLogic/migration/AiCore): model client (Ai:Model), request log, masking, staff/administrator checks (Ai).
				.Configure<api_server.AiCore.AiOptions>(configuration.GetSection(api_server.AiCore.AiOptions.SectionName))
				.AddSingleton(api_server.AiCore.AiModelSettings.Load(configuration))
				.AddSingleton<api_server.AiCore.IChatModelClient, api_server.AiCore.OpenAiCompatibleChatClient>()
				.AddScoped<api_server.AiCore.IAiRequestLogService, api_server.AiCore.AiRequestLogService>()
				.AddScoped<api_server.AiCore.IAiAccessService, api_server.AiCore.AiAccessService>()
				.AddScoped<api_server.AiBart.IBartBrain, api_server.AiBart.BartBrain>()
				.AddScoped<api_server.AiBart.IBartService, api_server.AiBart.BartService>()
				.AddScoped<api_server.AiAgent.IAgentLedgerService, api_server.AiAgent.AgentLedgerService>()
				.AddScoped<api_server.AiAgent.IAgentDataService, api_server.AiAgent.AgentDataService>()
				.AddScoped<api_server.AiAgent.IAgentService, api_server.AiAgent.AgentService>()
				// Company map weather (companyMapWeather_spec.md): settings, then the provider sources and services.
				.AddSingleton(api_server.MapWeather.MapWeatherOptions.Load(configuration))
				.AddHostedService<api_server.MapWeather.MapWeatherStartupLog>()
				.AddSingleton<api_server.MapWeather.OpenWeatherUpstreamLimiter>()
				.AddSingleton<api_server.MapWeather.IWeatherFieldSource, api_server.MapWeather.OpenWeatherFieldSource>()
				.AddSingleton<api_server.MapWeather.IWeatherFieldService, api_server.MapWeather.WeatherFieldService>()
				.AddSingleton<api_server.MapWeather.IRadarPictureSource, api_server.MapWeather.HttpRadarPictureSource>()
				.AddSingleton<api_server.MapWeather.IWeatherTileSource, api_server.MapWeather.OpenWeatherRadarTileSource>()
				.AddSingleton<api_server.MapWeather.IWeatherRadarService, api_server.MapWeather.WeatherRadarService>()
				.AddSingleton<api_server.MapWeather.IRoadConditionSource, api_server.MapWeather.OpenWeatherRoadRiskSource>()
				.AddSingleton<api_server.MapWeather.RoadConditionCache>()
				.AddScoped<api_server.MapWeather.IRoadConditionService, api_server.MapWeather.RoadConditionService>()
				.AddSingleton<api_server.MapWeather.IWeatherForecastSource, api_server.MapWeather.OpenWeatherForecastSource>()
				.AddSingleton<api_server.MapWeather.WeatherForecastCache>()
				.AddScoped<api_server.MapWeather.ICompanyForecastLocation, api_server.MapWeather.CompanyLocationForecastLocation>()
				// Address-to-point fallback for the company forecast: finds nothing until a geocoder adapter replaces it (registered only when Geocoding:Enabled).
				.AddSingleton<api_server.MapWeather.ICompanyAddressLocator, api_server.MapWeather.NoCompanyAddressLocator>()
				.AddSingleton<api_server.MapWeather.CompanyAddressPlaceCache>()
				.AddScoped<api_server.MapWeather.IWeatherForecastService, api_server.MapWeather.WeatherForecastService>()
				.AddScoped<api_server.MapWeather.IMapWeatherPlaceService, api_server.MapWeather.MapWeatherPlaceService>()
				// Address lookup (geocoding_spec.md): the library (exs.geocoding) from the "Geocoding" section. The Postgres store is registered first, so the library keeps it
				// instead of its memory store (TryAdd); the cleanup deletes expired rows daily. Off unless Geocoding:Enabled is true.
				.AddSingleton<exs.Geocoding.IGeocodeCacheStore, api_server.Geocoding.PostgresGeocodeCacheStore>()
				// OpenWeather: Geocoding:Providers:openweather:ApiKey, then its environment variable, then the map weather Maps key (same account).
				.AddGeocoding(GeocodingOptionsWithMapWeatherKey(configuration))
				.AddHostedService<api_server.Geocoding.GeocodeCacheCleanup>()
				.AddScoped<api_server.Geocoding.IGeocodingService, api_server.Geocoding.GeocodingService>()
				;
			services.AddHttpClient(api_server.AiCore.OpenAiCompatibleChatClient.HttpClientName);
			// No request logging for the weather providers: their URLs carry the API key in the query string.
			services.AddHttpClient(api_server.MapWeather.OpenWeatherFieldSource.HttpClientName).RemoveAllLoggers();
		}

		/// <summary>The "Geocoding" section, with the OpenWeather provider's key taken from the map weather Maps key when geocoding has none of its own.</summary>
		private static GeocodingOptions GeocodingOptionsWithMapWeatherKey(IConfiguration configuration)
		{
			var options = new GeocodingOptions();
			configuration.GetSection(GeocodingOptions.SectionName).Bind(options);
			foreach (var provider in options.Providers.Values.Where(p => string.Equals(p.Type, "OpenWeather", StringComparison.OrdinalIgnoreCase)))
			{
				var ownEnvironmentKey = string.IsNullOrWhiteSpace(provider.ApiKeyEnvironmentVariable) ? null : Environment.GetEnvironmentVariable(provider.ApiKeyEnvironmentVariable);
				if (string.IsNullOrWhiteSpace(provider.ApiKey) && string.IsNullOrWhiteSpace(ownEnvironmentKey))
				{
					provider.ApiKey = api_server.MapWeather.MapWeatherOptions.Load(configuration).ResolveMapsApiKey();
				}
			}
			return options;
		}
	}
}
