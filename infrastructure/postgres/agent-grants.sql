GRANT USAGE ON SCHEMA agent, pulse TO sentinela_runtime;
GRANT SELECT, INSERT, UPDATE ON agent.enrollments, agent.installations, pulse.installation_state TO sentinela_runtime;
