-- OPTIONAL. AuditLog: records manager actions such as overriding a locked match, rescoring, issuing or revoking adjustments.
CREATE TABLE IF NOT EXISTS AuditLog (
    Id            INTEGER NOT NULL CONSTRAINT PK_AuditLog PRIMARY KEY AUTOINCREMENT,
    LeagueId      INTEGER NULL,
    ActorPlayerId INTEGER NOT NULL,
    Action        TEXT    NOT NULL,   -- e.g. MatchOverride, AdjustmentIssued, AdjustmentRevoked
    EntityType    TEXT    NOT NULL,
    EntityId      TEXT    NOT NULL,
    Details       TEXT    NULL,       -- JSON of old and new values
    CreatedAt     TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    CONSTRAINT FK_AuditLog_Leagues FOREIGN KEY (LeagueId) REFERENCES Leagues (Id),
    CONSTRAINT FK_AuditLog_Actor FOREIGN KEY (ActorPlayerId) REFERENCES Players (Id)
);

CREATE INDEX IF NOT EXISTS IX_AuditLog_League_Created ON AuditLog (LeagueId, CreatedAt DESC);
