-- Records each army's Force Disposition (Warhammer 40,000 11th edition):
--   PhaseRosters.ForceDisposition  the one a player usually picks with this roster
--   MatchArmies.ForceDisposition   the one actually picked for that battle (entered with the result; defaults to the roster's)
-- Stored as text: 'TakeAndHold', 'Disruption', 'PurgeTheFoe', 'PriorityAssets', 'Reconnaissance'. Existing rows stay NULL ("not recorded").
-- Run once, after 004:  sqlite3 league.db ".read Migrations/005_force_disposition.sql"
-- Not safe to re-run: SQLite fails with "duplicate column name" if the columns are already there.
ALTER TABLE PhaseRosters ADD COLUMN ForceDisposition TEXT NULL
    CONSTRAINT CK_PhaseRosters_ForceDisposition CHECK (ForceDisposition IS NULL OR ForceDisposition IN ('TakeAndHold', 'Disruption', 'PurgeTheFoe', 'PriorityAssets', 'Reconnaissance'));
ALTER TABLE MatchArmies ADD COLUMN ForceDisposition TEXT NULL
    CONSTRAINT CK_MatchArmies_ForceDisposition CHECK (ForceDisposition IS NULL OR ForceDisposition IN ('TakeAndHold', 'Disruption', 'PurgeTheFoe', 'PriorityAssets', 'Reconnaissance'));
