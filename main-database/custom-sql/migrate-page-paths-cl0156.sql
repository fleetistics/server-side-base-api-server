-- One-time migration: align ApplicationPage.Path (and unlinked ApplicationMenuItem.Path)
-- with the CL-0156 menu/folder structure:
--   1. Drop the removed "add-ons/" prefix from all 33 add-on page paths.
--   2. Move "quick-order" -> "admin/quick-order" (CL-0135).
--   3. Move "admin/billing/addons" -> "admin/connections" (CL-0110).
--
-- Safe to re-run (idempotent): skips any row if the target Path already exists for ClientApplicationId = 1.
-- Does NOT touch:
--   - Already-migrated area paths (fleet-management/*, company-management/*, org-structure/*, admin/configuration).
--   - portal-admin/roles (CL-0147 keeps route/id unchanged; UI label only).
--   - Removed/split stubs with no 1:1 target (add-ons/index, admin/integrations, admin/security/role-manager, support-training/training).

BEGIN;

WITH mapping (old_path, new_path, new_class_name, new_title, old_url, new_url) AS (
	VALUES
		-- Standalone add-ons promoted to root
		('add-ons/form-builder',               'form-builder',               'FormBuilder',              NULL,          '/add-ons/form-builder',               '/form-builder'),
		('add-ons/kiosk',                      'kiosk',                      'Kiosk',                    NULL,          '/add-ons/kiosk',                      '/kiosk'),

		-- Citizen Manager
		('add-ons/citizen-manager/index',      'citizen-manager/index',      'CitizenManager',           NULL,          '/add-ons/citizen-manager',            '/citizen-manager'),
		('add-ons/citizen-manager/report-form','citizen-manager/report-form','CitizenManagerReportForm', NULL,          '/add-ons/citizen-manager/report-form','/citizen-manager/report-form'),
		('add-ons/citizen-manager/reports',    'citizen-manager/reports',    'CitizenManagerReports',    NULL,          '/add-ons/citizen-manager/reports',    '/citizen-manager/reports'),
		('add-ons/citizen-manager/tickets',    'citizen-manager/tickets',    'CitizenManagerTickets',    NULL,          '/add-ons/citizen-manager/tickets',    '/citizen-manager/tickets'),

		-- Driver Manager
		('add-ons/driver-manager/index',       'driver-manager/index',       'DriverManager',            NULL,          '/add-ons/driver-manager',             '/driver-manager'),
		('add-ons/driver-manager/background',  'driver-manager/background',  'DriverManagerBackground',  NULL,          '/add-ons/driver-manager/background',  '/driver-manager/background'),
		('add-ons/driver-manager/dashboard',   'driver-manager/dashboard',   'DriverManagerDashboard',   NULL,          '/add-ons/driver-manager/dashboard',   '/driver-manager/dashboard'),
		('add-ons/driver-manager/drivers',     'driver-manager/drivers',     'DriverManagerDrivers',     NULL,          '/add-ons/driver-manager/drivers',     '/driver-manager/drivers'),
		('add-ons/driver-manager/groups',      'driver-manager/groups',      'DriverManagerGroups',      NULL,          '/add-ons/driver-manager/groups',      '/driver-manager/groups'),
		('add-ons/driver-manager/hiring',      'driver-manager/hiring',      'DriverManagerHiring',      NULL,          '/add-ons/driver-manager/hiring',      '/driver-manager/hiring'),
		('add-ons/driver-manager/training',    'driver-manager/training',    'DriverManagerTraining',    NULL,          '/add-ons/driver-manager/training',    '/driver-manager/training'),

		-- Fleet (unmigrated stubs; migrated Fleet pages already use fleet-management/*)
		('add-ons/fleet/geofences',            'fleet/geofences',            'FleetGeofences',           NULL,          '/add-ons/fleet/geofences',            '/fleet/geofences'),
		('add-ons/fleet/groups',               'fleet/groups',               'FleetGroups',              NULL,          '/add-ons/fleet/groups',               '/fleet/groups'),
		('add-ons/fleet/incidents',            'fleet/incidents',            'FleetIncidents',           NULL,          '/add-ons/fleet/incidents',            '/fleet/incidents'),
		('add-ons/fleet/maintenance',          'fleet/maintenance',          'FleetMaintenance',         NULL,          '/add-ons/fleet/maintenance',          '/fleet/maintenance'),
		('add-ons/fleet/technicians',          'fleet/technicians',          'FleetTechnicians',         NULL,          '/add-ons/fleet/technicians',          '/fleet/technicians'),
		('add-ons/fleet/work-orders',          'fleet/work-orders',          'FleetWorkOrders',          NULL,          '/add-ons/fleet/work-orders',          '/fleet/work-orders'),

		-- Fuel (unmigrated stubs; migrated Fuel dashboard already uses fleet-management/fuel)
		('add-ons/fuel/reports',               'fuel/reports',               'FuelReports',              NULL,          '/add-ons/fuel/reports',               '/fuel/reports'),
		('add-ons/fuel/transactions',          'fuel/transactions',          'FuelTransactions',         NULL,          '/add-ons/fuel/transactions',          '/fuel/transactions'),

		-- Inventory
		('add-ons/inventory/index',            'inventory/index',            'Inventory',                NULL,          '/add-ons/inventory',                  '/inventory'),
		('add-ons/inventory/checkouts',        'inventory/checkouts',        'InventoryCheckouts',       NULL,          '/add-ons/inventory/checkouts',        '/inventory/checkouts'),
		('add-ons/inventory/orders',           'inventory/orders',           'InventoryOrders',          NULL,          '/add-ons/inventory/orders',           '/inventory/orders'),
		('add-ons/inventory/stock',            'inventory/stock',            'InventoryStock',           NULL,          '/add-ons/inventory/stock',            '/inventory/stock'),

		-- Rentals
		('add-ons/rentals/index',              'rentals/index',              'Rentals',                  NULL,          '/add-ons/rentals',                    '/rentals'),
		('add-ons/rentals/active',             'rentals/active',             'RentalsActive',            NULL,          '/add-ons/rentals/active',             '/rentals/active'),
		('add-ons/rentals/calendar',           'rentals/calendar',           'RentalsCalendar',          NULL,          '/add-ons/rentals/calendar',           '/rentals/calendar'),
		('add-ons/rentals/equipment',          'rentals/equipment',          'RentalsEquipment',         NULL,          '/add-ons/rentals/equipment',          '/rentals/equipment'),

		-- Roadside
		('add-ons/roadside/index',             'roadside/index',             'Roadside',                 NULL,          '/add-ons/roadside',                   '/roadside'),
		('add-ons/roadside/events',            'roadside/events',            'RoadsideEvents',           NULL,          '/add-ons/roadside/events',            '/roadside/events'),
		('add-ons/roadside/log',               'roadside/log',               'RoadsideLog',              NULL,          '/add-ons/roadside/log',               '/roadside/log'),
		('add-ons/roadside/settings',          'roadside/settings',          'RoadsideSettings',         NULL,          '/add-ons/roadside/settings',          '/roadside/settings'),

		-- Admin moves (CL-0135 Quick Order, CL-0110 Connections)
		('quick-order',                        'admin/quick-order',          'AdminQuickOrder',          NULL,          '/quick-order',                        '/admin/quick-order'),
		('admin/billing/addons',               'admin/connections',          'AdminConnections',         'Connections', '/admin/billing/addons',               '/admin/connections')
),
updated_pages AS (
	UPDATE application_page p
	SET
		"Path"          = m.new_path,
		"CodeClassName" = m.new_class_name,
		"Title"         = COALESCE(m.new_title, p."Title")
	FROM mapping m
	WHERE p."ClientApplicationId" = 1
	  AND p."Path" = m.old_path
	  AND NOT EXISTS (
		  SELECT 1
		  FROM application_page existing
		  WHERE existing."ClientApplicationId" = 1
		    AND existing."Path" = m.new_path
	  )
	RETURNING p."Id", m.old_path, p."Path" AS new_path
)
UPDATE application_menu_item mi
SET "Path" = m.new_url
FROM mapping m
WHERE mi."ApplicationPageId" IS NULL
  AND mi."Path" = m.old_url;

COMMIT;

-- Verification query:
-- SELECT "Id", "Path", "CodeClassName", "Title", "CodeSyncState"
-- FROM application_page
-- WHERE "ClientApplicationId" = 1
-- ORDER BY "Path";
