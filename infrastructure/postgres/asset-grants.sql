GRANT USAGE ON SCHEMA assets, inventory, audit TO sentinela_runtime;
GRANT SELECT, INSERT, UPDATE ON assets.assets, assets.sectors, assets.sector_assignments TO sentinela_runtime;
GRANT DELETE ON assets.sectors TO sentinela_runtime;
GRANT SELECT, INSERT ON assets.history, inventory.observations, inventory.addresses TO sentinela_runtime;
GRANT INSERT ON audit.asset_events TO sentinela_runtime;
