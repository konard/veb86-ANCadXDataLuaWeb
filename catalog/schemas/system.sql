CREATE TABLE IF NOT EXISTS Manufacturer(
 id INTEGER PRIMARY KEY, code TEXT UNIQUE NOT NULL, name TEXT NOT NULL, website TEXT,
 kind TEXT NOT NULL CHECK(kind IN ('manufacturer','equipment')),
 catalogDatabase TEXT NOT NULL, version TEXT NOT NULL, active INTEGER NOT NULL DEFAULT 1);
CREATE TABLE IF NOT EXISTS Settings(key TEXT PRIMARY KEY, value TEXT);
