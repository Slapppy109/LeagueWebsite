-- Photos: metadata only. The image file lives on disk in Photos:Path (default Back/LeagueApi/App_Data/photos), named by its Id.
-- Paint evidence points at photos from PaintSubmissions. MatchId is for optional match photos.
-- Id is a GUID stored as text. SQLite has no NEWID(), so the API generates it (Guid.NewGuid()); EF Core does this
-- automatically for Guid keys.
CREATE TABLE IF NOT EXISTS Photos (
    Id                 TEXT    NOT NULL CONSTRAINT PK_Photos PRIMARY KEY,
    UploadedByPlayerId INTEGER NOT NULL,
    SizeBytes          INTEGER NOT NULL,
    CreatedAt          TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    MatchId            INTEGER NULL,
    CONSTRAINT FK_Photos_Players FOREIGN KEY (UploadedByPlayerId) REFERENCES Players (Id),
    CONSTRAINT FK_Photos_Matches FOREIGN KEY (MatchId) REFERENCES Matches (Id),
    CONSTRAINT CK_Photos_Size CHECK (SizeBytes > 0)
);

CREATE INDEX IF NOT EXISTS IX_Photos_Match ON Photos (MatchId) WHERE MatchId IS NOT NULL;
