-- Adds the "one open before-photo request per player per phase" index to a league.db created before it existed.
-- At the start of each phase the API asks every player to upload a before photo first (a BeforePhotoRequested
-- notification); this index stops a player getting the same request twice.
-- Run once:  sqlite3 league.db ".read Migrations/002_before_photo_requests.sql"   (safe to re-run)
CREATE UNIQUE INDEX IF NOT EXISTS UX_Notifications_OpenBeforePhoto ON Notifications (RecipientPlayerId, PhaseId)
    WHERE Type = 'BeforePhotoRequested' AND ResolvedAt IS NULL;
