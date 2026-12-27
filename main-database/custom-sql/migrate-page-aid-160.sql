-- AID-160 Terms of Sale: the page 'portal-admin/terms-of-sale' (address /portal-admin/terms-of-sale) of the portal
-- (ClientApplicationId 1), and in the standard menu (menu 1) the item "Terms of Sale" directly under Portal Admin. The page row
-- has the values Sync pages would give it (CodeClassName and Title derived from the path, CodeSyncState 1 = present in the code).
-- Status and dividers are those of the siblings. No grant and no other row is changed: a role sees the item once it may view it.
--
-- Company copies of the menu are not touched: they do not get the item until the company adds it or its menu is reset.
-- Safe to run twice and after Sync pages has added the page row. Runs in one transaction (a single DO block) and stops with an
-- error, changing nothing, when the Portal Admin item of menu 1 is missing or not unique.

DO $$
DECLARE
	v_menu_id constant integer := 1;
	v_path constant text := 'portal-admin/terms-of-sale';
	v_count integer;
	v_parent_id integer;
	v_page_id integer;
	v_item_id integer;
	v_order smallint;
BEGIN
	SELECT count(*), min("Id") INTO v_count, v_parent_id
	FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" IS NULL AND "Title" = 'Portal Admin';
	IF v_count <> 1 THEN
		RAISE EXCEPTION 'menu % has % top-level items "Portal Admin", expected 1: nothing was changed', v_menu_id, v_count;
	END IF;

	INSERT INTO application_page ("ClientApplicationId", "Path", "CodeClassName", "Title", "CodeSyncState", "StatusId", "DevKind")
	VALUES (1, v_path, 'PortalAdminTermsOfSale', 'Terms Of Sale', 1, 0, 0)
	ON CONFLICT ("ClientApplicationId", "Path") DO UPDATE SET "CodeClassName" = 'PortalAdminTermsOfSale', "CodeSyncState" = 1
	WHERE application_page."CodeSyncState" <> 1 OR application_page."CodeClassName" IS DISTINCT FROM 'PortalAdminTermsOfSale';
	SELECT "Id" INTO STRICT v_page_id FROM application_page WHERE "ClientApplicationId" = 1 AND "Path" = v_path;

	SELECT "Id" INTO v_item_id FROM application_menu_item
	WHERE "MenuId" = v_menu_id AND ("ApplicationPageId" = v_page_id OR "Path" = '/' || v_path) ORDER BY "Id" LIMIT 1;
	IF v_item_id IS NOT NULL THEN
		RAISE NOTICE 'menu item % already opens the page %, not added', v_item_id, v_path;
		RETURN;
	END IF;

	SELECT COALESCE(max("OrderBy"), 0) + 1 INTO v_order FROM application_menu_item WHERE "MenuId" = v_menu_id AND "ParentId" = v_parent_id;
	INSERT INTO application_menu_item ("MenuId", "Title", "Icon", "ParentId", "DividerBefore", "DividerAfter", "StatusId", "OrderBy", "ApplicationPageId")
	VALUES (v_menu_id, 'Terms of Sale', 'FileText', v_parent_id, false, false, 1, v_order, v_page_id)
	RETURNING "Id" INTO v_item_id;
	RAISE NOTICE 'inserted menu item % (page %) under %', v_item_id, v_page_id, v_parent_id;
END $$;

-- Check:
-- SELECT i."Id", i."Title", i."Icon", i."ParentId", i."OrderBy", p."Path", p."CodeClassName" FROM application_menu_item i
-- LEFT JOIN application_page p ON p."Id" = i."ApplicationPageId" WHERE p."Path" = 'portal-admin/terms-of-sale';
