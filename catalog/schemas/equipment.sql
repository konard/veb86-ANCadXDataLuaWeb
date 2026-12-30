CREATE TABLE IF NOT EXISTS ElectricalRatings(
 device INTEGER PRIMARY KEY REFERENCES Device, voltage REAL, current REAL,
 poles INTEGER, breakingCapacity REAL, tripCurve TEXT, mounting TEXT, verified INTEGER NOT NULL, source TEXT NOT NULL);
CREATE INDEX IF NOT EXISTS rated ON ElectricalRatings(current,voltage,poles);
