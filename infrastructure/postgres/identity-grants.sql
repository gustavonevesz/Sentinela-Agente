GRANT USAGE ON SCHEMA identity, audit TO sentinela_runtime;
GRANT SELECT, INSERT, UPDATE ON identity.accounts, identity.sessions, identity.challenges TO sentinela_runtime;
GRANT INSERT ON audit.events TO sentinela_runtime;
