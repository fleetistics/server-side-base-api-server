-- One-time idempotent migration: update application_menu_item for MenuId = 1 ("Main")
-- to match the latest CL-0156 design menu structure (A-Z submenus except Jobs work-order,
-- Add-ons parent removed and its 12 children promoted to root A-Z, Quick Order under Admin,
-- Modules & Connections -> Admin > Connections, Roles -> Clearances, plus new CL-0156 items).
--
-- Prerequisites:
--   Run migrate-page-paths-cl0156.sql first so application_page."Path" has the updated paths.
--   (This script also matches old paths as fallback, so existing menu item Ids and Role2MenuItem
--   grants are preserved even if an item moved parents or changed title.)
--
-- Preserves:
--   - Existing ApplicationMenuItem.Id values (keeps Role2MenuItem grants & company SourceItemId links).
--   - Existing portal-only Developer items: Pages & Message Templates.
--
-- Removes obsolete items from MenuId = 1 (clearing Role2MenuItem and company SourceItemId refs first):
--   - Root "Add-ons" group (children moved to root)
--   - "Admin > Integrations" (merged into Admin > Connections, CL-0110)
--   - "Admin > Security > Role Manager" (merged into Admin > User Management > Clearances, CL-0148)

DO $$
DECLARE
	v_menu_id constant integer := 1;
	v_app_id  constant smallint := 1;
	r record;
	v_parent_id integer;
	v_page_id integer;
	v_existing_id integer;
	v_used_ids integer[] := ARRAY[]::integer[];
	v_updated integer := 0;
	v_inserted integer := 0;
	v_removed integer := 0;
BEGIN
	IF NOT EXISTS (SELECT 1 FROM application_menu WHERE "Id" = v_menu_id) THEN
		RAISE EXCEPTION 'application_menu % does not exist', v_menu_id;
	END IF;

	CREATE TEMP TABLE desired_menu (
		seq          serial,
		nav_key      text PRIMARY KEY,
		parent_key   text,
		title        text NOT NULL,
		old_title    text,
		icon         text,
		ord          smallint NOT NULL,
		path         text,       -- URL path (NULL for non-routable group-only headers)
		old_path     text,       -- previous URL path (fallback match)
		page_path    text,       -- application_page."Path" for ClientApplicationId = 1
		resolved_id  integer
	) ON COMMIT DROP;

	INSERT INTO desired_menu (nav_key, parent_key, title, old_title, icon, ord, path, old_path, page_path) VALUES
		-- Core top-level items
		('home',                        NULL,               'Home',                   NULL,                   'Home',          1,  '/home',                                  NULL,                                 'home'),
		('dashboard',                   NULL,               'Dashboard',              NULL,                   'Dashboard',     2,  '/dashboard',                             NULL,                                 'dashboard'),
		('map',                         NULL,               'Map',                    NULL,                   'Map',           3,  '/map',                                   NULL,                                 'map'),

		-- Jobs (keepOrder CL-0151: order of work)
		('jobs',                        NULL,               'Jobs',                   NULL,                   'Clipboard',     4,  '/jobs',                                  NULL,                                 'jobs/index'),
		('jobs/quotes',                 'jobs',             'Quotes',                 'Quote',                'FileText',      1,  '/jobs/quotes',                           NULL,                                 'jobs/quotes'),
		('jobs/field-reminders',        'jobs',             'Jobs',                   NULL,                   'Bell',          2,  '/jobs/field-reminders',                  NULL,                                 'jobs/field-reminders'),
		('jobs/schedule',               'jobs',             'Calendar',               NULL,                   'Calendar',      3,  '/jobs/schedule',                         NULL,                                 'jobs/schedule'),
		('jobs/tasks',                  'jobs',             'Tasks',                  NULL,                   'CheckSquare',   4,  '/jobs/tasks',                            NULL,                                 'jobs/tasks'),
		('jobs/progress',               'jobs',             'Progress',               NULL,                   'Activity',      5,  '/jobs/progress',                         NULL,                                 'jobs/progress'),
		('jobs/invoices',               'jobs',             'Invoices',               'Invoice',              'Receipt',       6,  '/jobs/invoices',                         NULL,                                 'jobs/invoices'),
		('jobs/payments',               'jobs',             'Payments',               'Payment',              'CreditCard',    7,  '/jobs/payments',                         NULL,                                 'jobs/payments'),

		-- Contacts (A-Z)
		('contacts',                    NULL,               'Contacts',               NULL,                   'Users',         5,  '/contacts',                              NULL,                                 'contacts/index'),
		('contacts/activities',         'contacts',         'Activities',             NULL,                   'Activity',      1,  '/contacts/activities',                   NULL,                                 'contacts/activities'),
		('contacts/companies',          'contacts',         'Companies',              NULL,                   'Building',      2,  '/contacts/companies',                    NULL,                                 'contacts/companies'),
		('contacts/list',               'contacts',         'Contacts',               NULL,                   'User',          3,  '/contacts/list',                         NULL,                                 'contacts/list'),
		('contacts/dashboard',          'contacts',         'Dashboard',              NULL,                   'Dashboard',     4,  '/contacts/dashboard',                    NULL,                                 'contacts/dashboard'),
		('contacts/messaging',          'contacts',         'Messaging',              NULL,                   'Message',       5,  '/contacts/messaging',                    NULL,                                 'contacts/messaging'),
		('contacts/sales',              'contacts',         'Sales',                  NULL,                   'Target',        6,  NULL,                                     NULL,                                 NULL),
		('contacts/sales/dashboard',    'contacts/sales',   'Dashboard',              NULL,                   'Dashboard',     1,  '/contacts/sales/dashboard',              NULL,                                 'contacts/sales/dashboard'),
		('contacts/sales/invoices',     'contacts/sales',   'Invoices',               NULL,                   'Receipt',       2,  '/contacts/sales/invoices',               NULL,                                 'contacts/sales/invoices'),
		('contacts/sales/opportunities','contacts/sales',   'Opportunities',          NULL,                   'Target',        3,  '/contacts/sales/opportunities',          NULL,                                 'contacts/sales/opportunities'),
		('contacts/sales/pipeline',     'contacts/sales',   'Pipeline',               NULL,                   'GitBranch',     4,  '/contacts/sales/pipeline',               NULL,                                 'contacts/sales/pipeline'),
		('contacts/sales/quotes',       'contacts/sales',   'Quotes',                 NULL,                   'FileText',      5,  '/contacts/sales/quotes',                 NULL,                                 'contacts/sales/quotes'),
		('contacts/sales/reports',      'contacts/sales',   'Reports',                NULL,                   'Trophy',        6,  '/contacts/sales/reports',                NULL,                                 'contacts/sales/reports'),

		-- Support & Training (A-Z)
		('support-training',            NULL,               'Support & Training',     NULL,                   'GraduationCap', 6,  '/support-training',                      NULL,                                 'support-training/index'),
		('support-training/docs',       'support-training', 'Documentation',          NULL,                   'FileText',      1,  '/support-training/documentation',        NULL,                                 'support-training/documentation'),
		('support-training/cases',      'support-training', 'Support Cases',          NULL,                   'Headset',       2,  '/support-training/cases',                NULL,                                 'support-training/cases'),
		('support-training/training',   'support-training', 'Training',               NULL,                   'GraduationCap', 3,  '/support-training/training',             NULL,                                 'support-training/training'),
		('support-training/tr-dash',    'support-training/training', 'Dashboard',     NULL,                   'Gauge',         1,  '/support-training/training/dashboard',   NULL,                                 'support-training/training/dashboard'),
		('support-training/tr-my',      'support-training/training', 'My training',   NULL,                   'GraduationCap', 2,  '/support-training/training/my-training', NULL,                                 'support-training/training/my-training'),

		-- Reports (A-Z)
		('reports',                     NULL,               'Reports',                NULL,                   'FileText',      7,  NULL,                                     NULL,                                 NULL),
		('reports/all',                 'reports',          'All Reports',            NULL,                   'FileText',      1,  '/reports/all',                           NULL,                                 'reports/all'),
		('reports/scheduled',           'reports',          'Scheduled Reports',      NULL,                   'Calendar',      2,  '/reports/scheduled',                     NULL,                                 'reports/scheduled'),

		-- Media Viewer
		('media-viewer',                NULL,               'Media Viewer',           NULL,                   'Film',          8,  '/media-viewer',                          NULL,                                 'media-viewer'),

		-- 12 Native Connections (promoted from Add-ons, A-Z, CL-0134)
		('ai-agent',                    NULL,               'AI Agent',               NULL,                   'Sparkles',      9,  '/ai-agent',                              NULL,                                 'ai-agent'),

		('citizen-manager',             NULL,               'Citizen Manager',        NULL,                   'Headset',       10, NULL,                                     NULL,                                 NULL),
		('citizen-manager/report-form', 'citizen-manager',  'Report Form',            NULL,                   'ExternalLink',  1,  '/citizen-manager/report-form',           '/add-ons/citizen-manager/report-form','citizen-manager/report-form'),
		('citizen-manager/tickets',     'citizen-manager',  'Reported Issues',        NULL,                   'Clipboard',     2,  '/citizen-manager/tickets',               '/add-ons/citizen-manager/tickets',   'citizen-manager/tickets'),
		('citizen-manager/reports',     'citizen-manager',  'Reports',                NULL,                   'FileText',      3,  '/citizen-manager/reports',               '/add-ons/citizen-manager/reports',   'citizen-manager/reports'),

		('driver-manager',              NULL,               'Driver Manager',         NULL,                   'UserCog',       11, '/driver-manager',                        '/add-ons/driver-manager',            'driver-manager/index'),
		('driver-manager/background',   'driver-manager',   'Checks',                 NULL,                   'Shield',        1,  '/driver-manager/background',             '/add-ons/driver-manager/background', 'driver-manager/background'),
		('driver-manager/dashboard',    'driver-manager',   'Dashboard',              NULL,                   'Dashboard',     2,  '/driver-manager/dashboard',              '/add-ons/driver-manager/dashboard',  'driver-manager/dashboard'),
		('driver-manager/drivers',      'driver-manager',   'Drivers',                NULL,                   'Users',         3,  '/driver-manager/drivers',                '/add-ons/driver-manager/drivers',    'driver-manager/drivers'),
		('driver-manager/groups',       'driver-manager',   'Groups',                 NULL,                   'UserCog',       4,  '/driver-manager/groups',                 '/add-ons/driver-manager/groups',     'driver-manager/groups'),
		('driver-manager/hiring',       'driver-manager',   'Hiring Pipeline',        NULL,                   'Briefcase',     5,  '/driver-manager/hiring',                 '/add-ons/driver-manager/hiring',     'driver-manager/hiring'),
		('driver-manager/training',     'driver-manager',   'Training',               NULL,                   'GraduationCap', 6,  '/driver-manager/training',               '/add-ons/driver-manager/training',   'driver-manager/training'),

		('fleet',                       NULL,               'Fleet',                  NULL,                   'Truck',         12, '/fleet-management/status',               '/add-ons/fleet',                     'fleet-management/status'),
		('fleet/administration',        'fleet',            'Administration',         NULL,                   'Settings',      1,  '/fleet-management/administration',       '/add-ons/fleet/administration',      'fleet-management/administration'),
		('fleet/expenses',              'fleet',            'Expenses',               NULL,                   'Receipt',       2,  '/fleet/expenses',                        NULL,                                 'fleet/expenses'),
		('fleet/field-app-activity',    'fleet',            'Field App Activity',     NULL,                   'Smartphone',    3,  '/fleet/field-app-activity',              NULL,                                 'fleet/field-app-activity'),
		('fleet/geofences',             'fleet',            'Geofences',              NULL,                   'MapPin',        4,  '/fleet/geofences',                       '/add-ons/fleet/geofences',           'fleet/geofences'),
		('fleet/groups',                'fleet',            'Groups',                 NULL,                   'Folder',        5,  '/fleet/groups',                          '/add-ons/fleet/groups',              'fleet/groups'),
		('fleet/incidents',             'fleet',            'Incidents',              'Incident Management',  'AlertTriangle', 6,  '/fleet/incidents',                       '/add-ons/fleet/incidents',           'fleet/incidents'),
		('fleet/maintenance',           'fleet',            'Maintenance',            NULL,                   'Wrench',        7,  '/fleet/maintenance',                     '/add-ons/fleet/maintenance',         'fleet/maintenance'),
		('fleet/work-orders',           'fleet',            'Maintenance Order',      NULL,                   'FileText',      8,  '/fleet/work-orders',                     '/add-ons/fleet/work-orders',         'fleet/work-orders'),
		('fleet/reports',               'fleet',            'Reports',                NULL,                   'FileText',      9,  '/fleet-management/reports',              '/add-ons/fleet/reports',             'fleet-management/reports'),
		('fleet/technicians',           'fleet',            'Technicians',            NULL,                   'Users',         10, '/fleet/technicians',                     '/add-ons/fleet/technicians',         'fleet/technicians'),

		('form-builder',                NULL,               'Form Builder',           NULL,                   'Clipboard',     13, '/form-builder',                          '/add-ons/form-builder',              'form-builder'),

		('fuel',                        NULL,               'Fuel',                   NULL,                   'Fuel',          14, '/fleet-management/fuel',                 '/add-ons/fuel',                      'fleet-management/fuel'),
		('fuel/dashboard',              'fuel',             'Dashboard',              NULL,                   'Dashboard',     1,  '/fleet-management/fuel',                 '/add-ons/fuel/dashboard',            'fleet-management/fuel'),
		('fuel/transactions',           'fuel',             'Fuel Cards',             NULL,                   'CreditCard',    2,  '/fuel/transactions',                     '/add-ons/fuel/transactions',         'fuel/transactions'),
		('fuel/reports',                'fuel',             'Reports',                NULL,                   'FileText',      3,  '/fuel/reports',                          '/add-ons/fuel/reports',              'fuel/reports'),

		('inventory',                   NULL,               'Inventory',              NULL,                   'Package',       15, '/inventory',                             '/add-ons/inventory',                 'inventory/index'),
		('inventory/checkouts',         'inventory',        'Check-Outs',             NULL,                   'Clipboard',     1,  '/inventory/checkouts',                   '/add-ons/inventory/checkouts',       'inventory/checkouts'),
		('inventory/orders',            'inventory',        'Orders',                 NULL,                   'Cart',          2,  '/inventory/orders',                      '/add-ons/inventory/orders',          'inventory/orders'),
		('inventory/stock',             'inventory',        'Stock',                  NULL,                   'Package',       3,  '/inventory/stock',                       '/add-ons/inventory/stock',           'inventory/stock'),

		('kiosk',                       NULL,               'Kiosk',                  NULL,                   'Clock',         16, '/kiosk',                                 '/add-ons/kiosk',                     'kiosk'),

		('rentals',                     NULL,               'Rentals',                NULL,                   'Briefcase',     17, '/rentals',                               '/add-ons/rentals',                   'rentals/index'),
		('rentals/active',              'rentals',          'Active Rentals',         NULL,                   'Clipboard',     1,  '/rentals/active',                        '/add-ons/rentals/active',            'rentals/active'),
		('rentals/calendar',            'rentals',          'Calendar',               NULL,                   'Calendar',      2,  '/rentals/calendar',                      '/add-ons/rentals/calendar',          'rentals/calendar'),
		('rentals/equipment',           'rentals',          'Equipment',              NULL,                   'Truck',         3,  '/rentals/equipment',                     '/add-ons/rentals/equipment',         'rentals/equipment'),

		('rideshare',                   NULL,               'Rideshare',              NULL,                   'Car',           18, '/rideshare',                             NULL,                                 'rideshare'),

		('roadside',                    NULL,               'Roadside',               NULL,                   'AlertTriangle', 19, NULL,                                     NULL,                                 NULL),
		('roadside/log',                'roadside',         'Event Log',              NULL,                   'Clipboard',     1,  '/roadside/log',                          '/add-ons/roadside/log',              'roadside/log'),
		('roadside/events',             'roadside',         'Roadside Events',        NULL,                   'AlertTriangle', 2,  '/roadside/events',                       '/add-ons/roadside/events',           'roadside/events'),
		('roadside/settings',           'roadside',         'Settings',               NULL,                   'Settings',      3,  '/roadside/settings',                     '/add-ons/roadside/settings',         'roadside/settings'),

		('weather',                     NULL,               'Weather',                NULL,                   'Cloud',         20, '/weather',                               NULL,                                 'weather'),

		-- Admin (A-Z)
		('admin',                       NULL,               'Admin',                  NULL,                   'Settings',      21, '/admin',                                 NULL,                                 'admin/index'),
		('admin/billing',               'admin',            'Billing',                NULL,                   'Receipt',       1,  '/admin/billing',                         NULL,                                 'admin/billing/index'),
		('admin/billing/e-signature',   'admin/billing',    'e-Signature',            NULL,                   'Edit',          1,  '/admin/billing/e-signature',             NULL,                                 'admin/billing/e-signature'),
		('admin/billing/invoices',      'admin/billing',    'Invoices',               NULL,                   'Receipt',       2,  '/admin/billing/invoices',                NULL,                                 'admin/billing/invoices'),
		('admin/billing/orders',        'admin/billing',    'Orders',                 NULL,                   'Cart',          3,  '/admin/billing/orders',                  NULL,                                 'admin/billing/orders'),
		('admin/billing/payment',       'admin/billing',    'Payment Details',        NULL,                   'CreditCard',    4,  '/admin/billing/payment-details',         NULL,                                 'admin/billing/payment-details'),
		('admin/billing/products',      'admin/billing',    'Products & Services',    NULL,                   'Package',       5,  '/admin/billing/products-services-pricing',NULL,                                'admin/billing/products-services-pricing'),
		('admin/billing/quotes',        'admin/billing',    'Quotes',                 NULL,                   'FileText',      6,  '/admin/billing/quotes',                  NULL,                                 'admin/billing/quotes'),
		('admin/billing/statement',     'admin/billing',    'Statement',              NULL,                   'FileText',      7,  '/admin/billing/statement',               NULL,                                 'admin/billing/statement'),
		('admin/billing/subscription',  'admin/billing',    'Subscription',           NULL,                   'CreditCard',    8,  '/admin/billing/subscription',            NULL,                                 'admin/billing/subscription'),
		('admin/communication',         'admin',            'Communication',          NULL,                   'Message',       2,  '/company-management/communication',      '/admin/communication',               'company-management/communication'),
		('admin/configuration',         'admin',            'Configuration',          NULL,                   'Settings',      3,  '/admin/configuration',                   NULL,                                 'admin/configuration'),
		('admin/connections',           'admin',            'Connections',            'Modules & Connections','Plug',          4,  '/admin/connections',                     '/admin/billing/addons',              'admin/connections'),
		('admin/field-app',             'admin',            'Field App',              NULL,                   'Smartphone',    5,  '/admin/field-app',                       NULL,                                 'admin/field-app'),
		('admin/kpi-standards',         'admin',            'KPIs',                   NULL,                   'Gauge',         6,  '/company-management/kpi-standards',      '/admin/kpi-standards',               'company-management/kpi-standards'),
		('admin/links',                 'admin',            'Links',                  NULL,                   'ExternalLink',  7,  '/company-management/links',              '/admin/links',                       'company-management/links'),
		('admin/map-icons',             'admin',            'Map Icons',              NULL,                   'MapPin',        8,  '/admin/map-icons',                       NULL,                                 'admin/map-icons'),
		('admin/canned-messages',       'admin',            'Messages',               NULL,                   'Message',       9,  '/company-management/canned-messages',    '/admin/canned-messages',             'company-management/canned-messages'),
		('admin/notifications',         'admin',            'Notifications',          NULL,                   'Bell',          10, '/admin/notifications',                   NULL,                                 'admin/notifications'),
		('admin/organization',          'admin',            'Organization',           NULL,                   'Building',      11, '/org-structure/organization',            NULL,                                 'org-structure/organization'),
		('admin/quick-order',           'admin',            'Quick Order',            NULL,                   'Cart',          12, '/admin/quick-order',                     '/quick-order',                       'admin/quick-order'),
		('admin/security',              'admin',            'Security',               NULL,                   'Lock',          13, NULL,                                     NULL,                                 NULL),
		('admin/security/audit-log',    'admin/security',   'Audit Log',              NULL,                   'Activity',      1,  '/admin/security/audit-log',              NULL,                                 'admin/security/audit-log'),
		('admin/security/settings',     'admin/security',   'Settings',               NULL,                   'Settings',      2,  '/admin/security/settings',               NULL,                                 'admin/security/settings'),
		('admin/time-off',              'admin',            'Time Off',               NULL,                   'Calendar',      14, '/admin/time-off',                        NULL,                                 'admin/time-off'),
		('admin/user-management',       'admin',            'User Management',        NULL,                   'Users',         15, '/admin/user-management',                 NULL,                                 'admin/user-management'),

		-- Portal Admin (A-Z)
		('portal-admin',                NULL,               'Portal Admin',           NULL,                   'Shield',        22, '/portal-admin',                          NULL,                                 'portal-admin/index'),
		('portal-admin/account-access', 'portal-admin',     'Account Access',         NULL,                   'Shield',        1,  '/portal-admin/account-access',           NULL,                                 'portal-admin/account-access'),
		('portal-admin/accounting',     'portal-admin',     'Accounting',             NULL,                   'Receipt',       2,  '/portal-admin/accounting',               NULL,                                 'portal-admin/accounting/index'),
		('portal-admin/acc-status',     'portal-admin/accounting', 'Account Status',  NULL,                   'CheckCircle',   1,  '/portal-admin/accounting/account-status',NULL,                                 'portal-admin/accounting/account-status'),
		('portal-admin/acc-summary',    'portal-admin/accounting', 'Billing Dashboard',NULL,                  'FileText',      2,  '/portal-admin/accounting/summary',       NULL,                                 'portal-admin/accounting/summary'),
		('portal-admin/acc-detail',     'portal-admin/accounting', 'Billing Detail',  NULL,                   'FileText',      3,  '/portal-admin/accounting/detail',        NULL,                                 'portal-admin/accounting/detail'),
		('portal-admin/acc-issues',     'portal-admin/accounting', 'Payment Issues',  NULL,                   'Alert',         4,  '/portal-admin/accounting/payment-issues',NULL,                                 'portal-admin/accounting/payment-issues'),
		('portal-admin/ai-query-log',   'portal-admin',     'AI Query Log',           NULL,                   'Message',       3,  '/portal-admin/ai-query-log',             NULL,                                 'portal-admin/ai-query-log'),
		('portal-admin/cases',          'portal-admin',     'Cases',                  NULL,                   'Headset',       4,  '/portal-admin/cases',                    NULL,                                 'portal-admin/cases'),
		('portal-admin/roles',          'portal-admin',     'Clearances',             'Roles',                'UserCog',       5,  '/portal-admin/roles',                    NULL,                                 'portal-admin/roles'),
		('portal-admin/conn-pricing',   'portal-admin',     'Connections & Pricing',  NULL,                   'Plug',          6,  '/portal-admin/connections-and-pricing',  NULL,                                 'portal-admin/connections-and-pricing'),
		('portal-admin/cust-notif',     'portal-admin',     'Customer Notifications', NULL,                   'Bell',          7,  '/portal-admin/customer-notifications',   NULL,                                 'portal-admin/customer-notifications'),
		('portal-admin/demo-accounts',  'portal-admin',     'Demo Accounts',          NULL,                   'Sparkles',      8,  '/portal-admin/demo-accounts',            NULL,                                 'portal-admin/demo-accounts'),
		('portal-admin/developer',      'portal-admin',     'Developer',              NULL,                   'Code',          9,  '/portal-admin/developer',                NULL,                                 'portal-admin/developer/index'),
		('portal-admin/dev-changelog',  'portal-admin/developer', 'Change Log',       NULL,                   'Clock',         1,  '/portal-admin/developer/change-log',     NULL,                                 'portal-admin/developer/change-log'),
		('portal-admin/dev-connections','portal-admin/developer', 'Connections',      NULL,                   'Plug',          2,  '/portal-admin/developer/connections',    NULL,                                 'portal-admin/developer/connections'),
		('portal-admin/dev-data',       'portal-admin/developer', 'Data Management',  NULL,                   'Database',      3,  '/portal-admin/developer/data-management',NULL,                                 'portal-admin/developer/data-management'),
		('portal-admin/dev-plan',       'portal-admin/developer', 'Dev Plan',         NULL,                   'FileText',      4,  '/portal-admin/developer/dev-plan',       NULL,                                 'portal-admin/developer/dev-plan'),
		('portal-admin/dev-map-icons',  'portal-admin/developer', 'Map Icons',        NULL,                   'MapPin',        5,  '/portal-admin/developer/map-icons',      NULL,                                 'portal-admin/developer/map-icons'),
		('portal-admin/dev-menu',       'portal-admin/developer', 'Menu Admin',       NULL,                   'Menu',          6,  '/portal-admin/developer/menu-admin',     NULL,                                 'portal-admin/developer/menu-admin'),
		('portal-admin/dev-msg-tpl',    'portal-admin/developer', 'Message Templates',NULL,                   'Message',       7,  '/portal-admin/developer/message-templates',NULL,                               'portal-admin/developer/message-templates'),
		('portal-admin/dev-net-mon',    'portal-admin/developer', 'Network Monitor',  NULL,                   'Activity',      8,  '/portal-admin/developer/network-monitor',NULL,                                 'portal-admin/developer/network-monitor'),
		('portal-admin/dev-packages',   'portal-admin/developer', 'Packages',         NULL,                   'Package',       9,  '/portal-admin/developer/packages',       NULL,                                 'portal-admin/developer/packages'),
		('portal-admin/dev-pages',      'portal-admin/developer', 'Pages',            NULL,                   'FileText',      10, '/portal-admin/developer/pages',          NULL,                                 'portal-admin/developer/pages'),
		('portal-admin/dev-specs',      'portal-admin/developer', 'Specs',            NULL,                   'Layers',        11, '/portal-admin/developer/specs',          NULL,                                 'portal-admin/developer/specs'),
		('portal-admin/documentation',  'portal-admin',     'Documentation',          NULL,                   'FileText',      10, '/portal-admin/documentation',            NULL,                                 'portal-admin/documentation'),
		('portal-admin/signup-review',  'portal-admin',     'Signup Review',          NULL,                   'UserPlus',      11, '/portal-admin/signup-review',            NULL,                                 'portal-admin/signup-review'),
		('portal-admin/training',       'portal-admin',     'Training',               NULL,                   'GraduationCap', 12, '/portal-admin/training',                 NULL,                                 'portal-admin/training'),
		('portal-admin/tr-checks',      'portal-admin/training', 'Course Checks',     NULL,                   'CheckCircle',   1,  '/portal-admin/training/course-checks',   NULL,                                 'portal-admin/training/course-checks'),
		('portal-admin/tr-feedback',    'portal-admin/training', 'Feedback',          NULL,                   'Message',       2,  '/portal-admin/training/feedback',        NULL,                                 'portal-admin/training/feedback');

	-- Upsert depth-first so every parent's resolved_id is known before its children are processed.
	FOR r IN SELECT * FROM desired_menu ORDER BY seq LOOP
		v_parent_id := NULL;
		IF r.parent_key IS NOT NULL THEN
			SELECT d.resolved_id INTO v_parent_id FROM desired_menu d WHERE d.nav_key = r.parent_key;
		END IF;

		-- Look up matching ApplicationPage (if already synced/present in DB)
		v_page_id := NULL;
		IF r.page_path IS NOT NULL THEN
			SELECT p."Id" INTO v_page_id
			FROM application_page p
			WHERE p."ClientApplicationId" = v_app_id AND p."Path" = r.page_path
			LIMIT 1;
		END IF;

		-- Find existing MenuId = 1 item (not already claimed) to update in place and preserve its Id
		v_existing_id := NULL;
		IF r.path IS NOT NULL THEN
			SELECT mi."Id" INTO v_existing_id
			FROM application_menu_item mi
			LEFT JOIN application_page p ON p."Id" = mi."ApplicationPageId"
			WHERE mi."MenuId" = v_menu_id
			  AND NOT (mi."Id" = ANY(v_used_ids))
			  AND (
				  (v_page_id IS NOT NULL AND mi."ApplicationPageId" = v_page_id)
				  OR (r.page_path IS NOT NULL AND p."Path" = r.page_path)
				  OR mi."Path" = r.path
				  OR (r.old_path IS NOT NULL AND mi."Path" = r.old_path)
			  )
			ORDER BY
				-- Prefer exact Title match (disambiguates Fuel vs Fuel > Dashboard sharing /fleet-management/fuel)
				(CASE WHEN mi."Title" = r.title OR (r.old_title IS NOT NULL AND mi."Title" = r.old_title) THEN 0 ELSE 1 END),
				(CASE WHEN mi."ParentId" IS NOT DISTINCT FROM v_parent_id THEN 0 ELSE 1 END),
				mi."Id"
			LIMIT 1;
		ELSE
			-- Group-only row (Path IS NULL): match by Title (or old_title)
			SELECT mi."Id" INTO v_existing_id
			FROM application_menu_item mi
			WHERE mi."MenuId" = v_menu_id
			  AND NOT (mi."Id" = ANY(v_used_ids))
			  AND mi."Path" IS NULL
			  AND mi."ApplicationPageId" IS NULL
			  AND (mi."Title" = r.title OR (r.old_title IS NOT NULL AND mi."Title" = r.old_title))
			ORDER BY
				(CASE WHEN mi."ParentId" IS NOT DISTINCT FROM v_parent_id THEN 0 ELSE 1 END),
				mi."Id"
			LIMIT 1;
		END IF;

		IF v_existing_id IS NOT NULL THEN
			UPDATE application_menu_item
			SET
				"Title"             = r.title,
				"Icon"              = r.icon,
				"ParentId"          = v_parent_id,
				"OrderBy"           = r.ord,
				"Path"              = CASE WHEN v_page_id IS NOT NULL THEN NULL ELSE r.path END,
				"ApplicationPageId" = COALESCE(v_page_id, "ApplicationPageId")
			WHERE "Id" = v_existing_id;

			v_updated := v_updated + 1;
		ELSE
			INSERT INTO application_menu_item ("MenuId", "Title", "Icon", "ParentId", "OrderBy", "Path", "ApplicationPageId")
			VALUES (
				v_menu_id,
				r.title,
				r.icon,
				v_parent_id,
				r.ord,
				CASE WHEN v_page_id IS NOT NULL THEN NULL ELSE r.path END,
				v_page_id
			)
			RETURNING "Id" INTO v_existing_id;

			v_inserted := v_inserted + 1;
		END IF;

		v_used_ids := array_append(v_used_ids, v_existing_id);
		UPDATE desired_menu SET resolved_id = v_existing_id WHERE nav_key = r.nav_key;
	END LOOP;

	-- Remove obsolete CL-0046 items from MenuId = 1 (only the 3 explicitly retired ones, if no children remain)
	CREATE TEMP TABLE obsolete_items ON COMMIT DROP AS
	SELECT mi."Id"
	FROM application_menu_item mi
	LEFT JOIN application_page p ON p."Id" = mi."ApplicationPageId"
	WHERE mi."MenuId" = v_menu_id
	  AND NOT (mi."Id" = ANY(v_used_ids))
	  AND (
		  (mi."Title" = 'Add-ons' AND mi."ParentId" IS NULL AND mi."Path" IS NULL)
		  OR mi."Path" IN ('/admin/integrations', '/admin/security/role-manager')
		  OR p."Path"  IN ('admin/integrations', 'admin/security/role-manager')
	  )
	  AND NOT EXISTS (
		  SELECT 1 FROM application_menu_item child WHERE child."ParentId" = mi."Id"
	  );

	UPDATE application_menu_item
	SET "SourceItemId" = NULL
	WHERE "SourceItemId" IN (SELECT "Id" FROM obsolete_items);

	DELETE FROM role2menu_item
	WHERE "ApplicationMenuItemId" IN (SELECT "Id" FROM obsolete_items);

	DELETE FROM application_menu_item
	WHERE "Id" IN (SELECT "Id" FROM obsolete_items);
	GET DIAGNOSTICS v_removed = ROW_COUNT;

	RAISE NOTICE 'Menu % updated to CL-0156: % updated, % inserted, % obsolete removed.', v_menu_id, v_updated, v_inserted, v_removed;
END $$;

-- Verification query: full tree for MenuId = 1 indented by depth
-- WITH RECURSIVE t AS (
--     SELECT mi."Id", mi."ParentId", mi."Title", COALESCE('/' || p."Path", mi."Path") AS route,
--            mi."OrderBy", 0 AS depth, lpad(mi."OrderBy"::text, 3, '0') AS sort
--     FROM application_menu_item mi
--     LEFT JOIN application_page p ON p."Id" = mi."ApplicationPageId"
--     WHERE mi."MenuId" = 1 AND mi."ParentId" IS NULL
--   UNION ALL
--     SELECT c."Id", c."ParentId", c."Title", COALESCE('/' || p."Path", c."Path") AS route,
--            c."OrderBy", t.depth + 1, t.sort || '.' || lpad(c."OrderBy"::text, 3, '0')
--     FROM application_menu_item c
--     LEFT JOIN application_page p ON p."Id" = c."ApplicationPageId"
--     JOIN t ON c."ParentId" = t."Id"
--     WHERE c."MenuId" = 1
-- )
-- SELECT "Id", repeat('  ', depth) || "Title" AS item, route FROM t ORDER BY sort;
