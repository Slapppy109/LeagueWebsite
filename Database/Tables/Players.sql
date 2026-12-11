-- Players: one profile row per registered user. ASP.NET Identity's AspNetUsers table should exist first
-- (SQLite only checks the foreign key when rows are written, so the table order is not strictly required).
CREATE TABLE IF NOT EXISTS Players (
    Id          INTEGER NOT NULL CONSTRAINT PK_Players PRIMARY KEY AUTOINCREMENT,
    UserId      TEXT    NOT NULL,
    DisplayName TEXT    NOT NULL,
    AvatarUrl   TEXT    NULL,
    Bio         TEXT    NULL,
    CreatedAt   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%d %H:%M:%f', 'now')),
    LastSignInAt TEXT   NULL,     -- UTC; shown on the Admin page
    DeletedAt   TEXT    NULL,     -- set when an admin deletes the account: the row stays as 'Deleted player'
    CONSTRAINT UQ_Players_UserId UNIQUE (UserId),
    CONSTRAINT FK_Players_AspNetUsers FOREIGN KEY (UserId) REFERENCES AspNetUsers (Id)
);
