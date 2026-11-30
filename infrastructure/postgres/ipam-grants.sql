GRANT USAGE ON SCHEMA ipam, alerts TO sentinela_runtime;
GRANT SELECT, INSERT ON ipam.contexts, ipam.ranges TO sentinela_runtime;
GRANT SELECT, INSERT, UPDATE ON ipam.interface_bindings, ipam.address_evidence, ipam.reservations TO sentinela_runtime;
GRANT SELECT, INSERT, UPDATE ON alerts.ip_conflicts TO sentinela_runtime;
GRANT SELECT, INSERT ON alerts.ip_conflict_events, alerts.ip_dismissals TO sentinela_runtime;
