-- =============================================================================
-- OPTIONAL, run once by hand: copy the inventory data from the old HemFoundation
-- database into this Hem_Inventory database.
--
-- 1. Run the app once first (it creates the tables).
-- 2. Open this file in pgAdmin on the Hem_Inventory database.
-- 3. Change the line "src text := ..." below to the OLD HemFoundation database
--    and run the whole file (as the postgres user).
--
-- Only reads the old database; nothing there is changed or deleted.
-- Runs only while no item has been added here yet. The default store and
-- categories that the app adds on its first start are replaced by the old ones.
-- Then copy the folder  <HemFoundation>/wwwroot/uploads/inventory
--                   to  <HemInventory>/wwwroot/uploads/inventory   (bills, photos).
-- =============================================================================

CREATE EXTENSION IF NOT EXISTS dblink;

DO $$
DECLARE
    -- the OLD database (change host / name / user / password)
    src    text := 'host=localhost port=5432 dbname=HemFoundation user=postgres password=CHANGE_ME';
    tables text[] := ARRAY['inv_categories', 'inv_locations', 'inv_vendors', 'inv_items', 'inv_stock',
                           'inv_purchases', 'inv_inwards', 'inv_issues', 'inv_returns', 'inv_damages',
                           'inv_assets', 'inv_asset_assignments', 'inv_transfers', 'inv_adjustments',
                           'inv_transactions'];
    t      text;
    cols   text;
    defs   text;
    seq    text;
    n      bigint;
BEGIN
    IF EXISTS (SELECT 1 FROM public.inv_items) THEN
        RAISE NOTICE 'Skipped: items were already added in this database.';
        RETURN;
    END IF;

    -- the starting rows added by the app
    DELETE FROM public.inv_categories WHERE created_by = 'setup';
    DELETE FROM public.inv_locations  WHERE created_by = 'setup';

    SET LOCAL session_replication_role = replica;   -- rows come in any order; links are checked by the old database

    FOREACH t IN ARRAY tables LOOP
        SELECT string_agg(quote_ident(a.attname), ', ' ORDER BY a.attnum),
               string_agg(quote_ident(a.attname) || ' ' || format_type(a.atttypid, a.atttypmod), ', ' ORDER BY a.attnum)
          INTO cols, defs
          FROM pg_attribute a
         WHERE a.attrelid = ('public.' || t)::regclass AND a.attnum > 0 AND NOT a.attisdropped;

        EXECUTE format('INSERT INTO public.%I (%s) SELECT * FROM dblink(%L, %L) AS x(%s)',
                       t, cols, src, format('SELECT %s FROM public.%I', cols, t), defs);
        GET DIAGNOSTICS n = ROW_COUNT;
        RAISE NOTICE '% : % rows', t, n;

        seq := NULL;
        IF EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid = ('public.' || t)::regclass AND attname = 'id' AND NOT attisdropped) THEN
            seq := pg_get_serial_sequence('public.' || t, 'id');
        END IF;
        IF seq IS NOT NULL THEN
            EXECUTE format('SELECT setval(%L, COALESCE((SELECT max(id) FROM public.%I), 0) + 1, false)', seq, t);
        END IF;
    END LOOP;
END $$;
