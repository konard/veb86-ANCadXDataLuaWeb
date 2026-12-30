"""Offline registry and incremental supplier import. Run with --help for usage."""
import argparse
import json
import re
import sqlite3
from contextlib import closing
from datetime import datetime, timezone
from pathlib import Path

schemas = Path(__file__).parent / 'schemas'


def schema(db, name):
    db.executescript((schemas / (name + '.sql')).read_text(encoding='utf8'))


def upsert(db, table, keys, row):
    columns = {r[1] for r in db.execute(f'PRAGMA table_info({table})')}
    if not row.keys() <= columns - {'id'}:
        raise ValueError(row.keys() - columns)
    updates = ','.join(f'{k}=excluded.{k}' for k in row if k not in keys)
    guard = f' WHERE excluded.verified OR NOT {table}.verified' if 'verified' in columns else ''
    db.execute(f'INSERT INTO {table}({",".join(row)}) VALUES({",".join("?" for _ in row)}) '
               f'ON CONFLICT({",".join(keys)}) DO UPDATE SET {updates}{guard}', list(row.values()))


def load_device(db, make, item, kind):
    row = item.copy()
    nested = {k: row.pop(k, []) for k in ('parameters', 'geometry', 'bom', 'compatibility', 'ratings', 'joints', 'forming')}
    if not row['article'] or row['article'].startswith('DEMO-') or not row['source']:
        raise ValueError(row)
    row.setdefault('verified', False)
    row.update(manufacturer=make, updated=datetime.now(timezone.utc).isoformat())
    upsert(db, 'Device', ('manufacturer', 'article'), row)
    device, = db.execute('SELECT id FROM Device WHERE manufacturer=? AND article=?',
                         (make, row['article'])).fetchone()
    for key, table, fields in (
            ('forming', 'FormConsumption', ('form','component')),
            ('joints', 'JointConsumption', ('connection','component')),
            ('parameters', 'DeviceParameters', ('key',)),
            ('geometry', 'DeviceGeometry', ('kind', 'format')),
            ('bom', 'DeviceBOM', ('component', 'included')),
            ('compatibility', 'DeviceCompatibility', ('target', 'type'))):
        for value in nested[key]:
            record = dict(value, device=device)
            record.setdefault('verified', False)
            record.setdefault('source', row['source'])
            if key == 'geometry':
                record.setdefault('format', '')
                record['parameters'] = json.dumps(record.get('parameters', {}))
            if key == 'compatibility':
                record['condition'] = json.dumps(record.get('condition', []))
            if record['verified'] and not record['source']:
                raise ValueError('Verified entry requires source')
            upsert(db, table, ('device', *fields), record)
    if nested['ratings']:
        if kind != 'equipment':
            raise ValueError('Electrical ratings require equipment catalog')
        upsert(db, 'ElectricalRatings', ('device',), dict(nested['ratings'], device=device,
                                                          verified=row['verified'], source=row['source']))


def register(root, data):
    code = data['code']
    if not re.fullmatch('[A-Z0-9_-]+', code):
        raise ValueError(code)
    kind = data.get('kind', 'manufacturer')
    if kind not in ('equipment', 'manufacturer') or not data['name'] or not data['version']:
        raise ValueError('Invalid catalog metadata')
    relative = 'equipment/equipment.sqlite' if kind == 'equipment' else f'manufacturers/{code.lower()}.sqlite'
    path = root / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    with closing(sqlite3.connect(path)) as db, db:
        db.execute('PRAGMA foreign_keys=ON')
        version = db.execute('PRAGMA user_version').fetchone()[0]
        tables = {r[0] for r in db.execute("SELECT name FROM sqlite_master WHERE type='table'")}
        if tables and (version != 1 or not {'Device','DeviceParameters','DeviceCompatibility',
                                            'DeviceGeometry','DeviceBOM'} <= tables):
            raise ValueError('Invalid product database')
        if version not in (0, 1):
            raise ValueError('Unsupported catalog version')
        schema(db, 'products')
        if kind == 'equipment':
            schema(db, 'equipment')
        for item in data.get('devices', []):
            load_device(db, code, item, kind)
        if db.execute('PRAGMA foreign_key_check').fetchone():
            raise ValueError('Invalid device reference')
        db.execute('ANALYZE')
    with closing(sqlite3.connect(root / 'system.sqlite')) as registry, registry:
        schema(registry, 'system')
        upsert(registry, 'Manufacturer', ('code',), dict(code=code, name=data['name'],
               website=data.get('website'), kind=kind, catalogDatabase=relative, version=data['version']))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('root', type=Path)
    parser.add_argument('files', nargs='*', type=Path)
    parser.add_argument('--combitech', action='store_true')
    parser.add_argument('--disable')
    parser.add_argument('--enable')
    args = parser.parse_args()
    if args.combitech:
        from combitech import catalog
        register(args.root, catalog())
    for path in args.files:
        register(args.root, json.loads(path.read_text(encoding='utf8')))
    for active, code in enumerate((args.disable, args.enable)):
        if code:
            with sqlite3.connect(args.root / 'system.sqlite') as registry:
                if not registry.execute('UPDATE Manufacturer SET active=? WHERE code=?', (active, code)).rowcount:
                    raise ValueError(code)
