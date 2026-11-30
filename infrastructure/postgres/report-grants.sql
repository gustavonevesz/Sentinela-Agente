GRANT USAGE ON SCHEMA reports TO sentinela_runtime;
GRANT SELECT, INSERT, UPDATE ON reports.schedule, reports.deliveries, reports.attempts TO sentinela_runtime;
GRANT SELECT, INSERT ON reports.snapshots, reports.files TO sentinela_runtime;
