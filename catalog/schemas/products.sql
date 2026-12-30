CREATE TABLE IF NOT EXISTS Device(
 id INTEGER PRIMARY KEY, manufacturer TEXT NOT NULL, article TEXT NOT NULL, name TEXT,
 series TEXT, family TEXT, category TEXT, deviceType TEXT, generator TEXT,
 description TEXT, material TEXT, coating TEXT, thickness REAL, perforated INTEGER,
 width REAL, height REAL, length REAL, radius REAL, angle REAL,
 image TEXT, active INTEGER NOT NULL DEFAULT 1, source TEXT NOT NULL,
 verified INTEGER NOT NULL DEFAULT 0, updated TEXT NOT NULL,
 UNIQUE(manufacturer,article));
CREATE INDEX IF NOT EXISTS series_type ON Device(series,deviceType);
CREATE INDEX IF NOT EXISTS family_generator ON Device(family,generator);
CREATE INDEX IF NOT EXISTS dimensions ON Device(width,height,coating);
CREATE TABLE IF NOT EXISTS DeviceParameters(
 device INTEGER REFERENCES Device, key TEXT, unit TEXT NOT NULL, type TEXT NOT NULL,
 value NOT NULL, verified INTEGER NOT NULL, source TEXT NOT NULL,
 CHECK((type='number' AND typeof(value) IN ('real','integer')) OR
       (type='text' AND typeof(value)='text') OR (type='boolean' AND value IN (0,1))),
 PRIMARY KEY(device,key));
CREATE INDEX IF NOT EXISTS parameter_filter ON DeviceParameters(key,value,device);
CREATE TABLE IF NOT EXISTS DeviceGeometry(
 id INTEGER PRIMARY KEY, device INTEGER REFERENCES Device, kind TEXT NOT NULL
 CHECK(kind IN ('parametric','model','external','none')), filePath TEXT, format TEXT,
 generator TEXT, parameters TEXT, source TEXT NOT NULL, verified INTEGER NOT NULL,
 UNIQUE(device,kind,format));
CREATE TABLE IF NOT EXISTS DeviceBOM(
 id INTEGER PRIMARY KEY, device INTEGER REFERENCES Device, component TEXT NOT NULL,
 quantity REAL NOT NULL CHECK(quantity>0), included INTEGER NOT NULL,
 source TEXT NOT NULL, verified INTEGER NOT NULL, UNIQUE(device,component,included));
CREATE TABLE IF NOT EXISTS DeviceCompatibility(
 id INTEGER PRIMARY KEY, device INTEGER REFERENCES Device, target TEXT NOT NULL,
 type TEXT NOT NULL CHECK(type IN ('TRAY_ACCESSORY','TRAY_COVER','TRAY_CONNECTOR',
 'FITTING_COVER','TRAY_DIVIDER','TRAY_SUPPORT','FASTENER','OTHER')),
 condition TEXT, incompatible INTEGER DEFAULT 0, source TEXT NOT NULL, verified INTEGER NOT NULL,
 UNIQUE(device,target,type));
PRAGMA user_version=1;
CREATE TABLE IF NOT EXISTS JointConsumption(
 device INTEGER REFERENCES Device, connection TEXT NOT NULL, component TEXT NOT NULL,
 quantity REAL NOT NULL CHECK(quantity>0), source TEXT NOT NULL, verified INTEGER NOT NULL,
 PRIMARY KEY(device,connection,component));
CREATE TABLE IF NOT EXISTS FormConsumption(
 device INTEGER REFERENCES Device, form TEXT NOT NULL, component TEXT NOT NULL,
 quantity REAL NOT NULL CHECK(quantity>0), source TEXT NOT NULL, verified INTEGER NOT NULL,
 PRIMARY KEY(device,form,component));
