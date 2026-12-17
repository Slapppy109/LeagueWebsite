-- RuleVersions: a league's rules as Markdown, one row per version (1, 2, 3 ...). The newest version is what players
-- see; older ones are kept as history. A manager imports a .md file on the Manage page, which adds the next version.
-- Size is checked by the API (up to 200 KB of text).
CREATE TABLE IF NOT EXISTS RuleVersions (
    Id          INTEGER NOT NULL CONSTRAINT PK_RuleVersions PRIMARY KEY AUTOINCREMENT,
    LeagueId    INTEGER NOT NULL,
    Version     INTEGER NOT NULL,
    FileName    TEXT    NOT NULL,     -- the imported file's name, e.g. rules.md
    Markdown    TEXT    NOT NULL,
    PublishedBy INTEGER NOT NULL,
    PublishedAt TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    CONSTRAINT UQ_RuleVersions_League_Version UNIQUE (LeagueId, Version),
    CONSTRAINT FK_RuleVersions_Leagues FOREIGN KEY (LeagueId) REFERENCES Leagues (Id),
    CONSTRAINT FK_RuleVersions_PublishedBy FOREIGN KEY (PublishedBy) REFERENCES Players (Id),
    CONSTRAINT CK_RuleVersions_Version CHECK (Version >= 1),
    CONSTRAINT CK_RuleVersions_Markdown CHECK (length(trim(Markdown)) > 0)
);
