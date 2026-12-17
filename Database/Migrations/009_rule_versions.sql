-- Manage page: league rules imported from a Markdown file, kept as numbered versions (RuleVersions).
-- Run once, from the Database folder, after 008:  sqlite3 league.db ".read Migrations/009_rule_versions.sql"
-- Safe to re-run (the table is created only if it isn't there).
.read Tables/RuleVersions.sql
