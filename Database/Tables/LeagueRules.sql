-- LeagueRules: ordered rule text shown on the league page.
CREATE TABLE IF NOT EXISTS LeagueRules (
    Id        INTEGER NOT NULL CONSTRAINT PK_LeagueRules PRIMARY KEY AUTOINCREMENT,
    LeagueId  INTEGER NOT NULL,
    Title     TEXT    NOT NULL,
    Body      TEXT    NOT NULL,
    SortOrder INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT FK_LeagueRules_Leagues FOREIGN KEY (LeagueId) REFERENCES Leagues (Id)
);

CREATE INDEX IF NOT EXISTS IX_LeagueRules_League ON LeagueRules (LeagueId, SortOrder);
