GRANT USAGE ON SCHEMA energy, calendar TO sentinela_runtime;
GRANT SELECT, INSERT, UPDATE ON energy.categories, energy.profiles, energy.policies, energy.exceptions, calendar.days TO sentinela_runtime;
GRANT SELECT, INSERT ON energy.runs, energy.decisions TO sentinela_runtime;
