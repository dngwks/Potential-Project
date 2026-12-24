"""Capture integrity migration and review-time verification for Provider snapshot/1."""
import hashlib, json

ORIGINS = ("captured", "legacy_baseline")

def _hash(fields):
    text=json.dumps(fields, separators=(',', ':'), ensure_ascii=False, allow_nan=False)
    return hashlib.sha256(text.encode('utf8')).hexdigest()

def _legacy_seal(career, branch, sha, day, scope, payload):
    return _hash([career, branch, sha, day, scope, payload])

def seal(career, branch, sha, day, scope, payload, origin):
    return _hash(["capture-integrity/2", career, branch, sha, day, scope, payload, origin])

def _migration_rows(conn):
    rows=conn.execute("""SELECT c.career,c.branch,c.sha,c.game_date,c.scope,c.payload,
                               i.content_sha,i.origin
                        FROM captures c LEFT JOIN capture_integrity i
                        ON c.career=i.career AND c.branch=i.branch AND c.sha=i.sha""").fetchall()
    if conn.execute('SELECT COUNT(*) FROM capture_integrity').fetchone()[0] != len(rows):
        raise ValueError('capture_integrity_migration_conflict')
    for career, branch, sha, day, scope, payload, expected, origin in rows:
        if origin not in ORIGINS or _legacy_seal(career, branch, sha, day, scope, payload) != expected:
            raise ValueError('capture_integrity_migration_conflict')
    return rows

def initialize(conn):
    # A v1 seal did not authenticate its origin. All existing v1 rows become
    # legacy baselines after validating their old content seals, atomically.
    with conn:
        conn.execute('BEGIN IMMEDIATE')
        conn.execute('CREATE TABLE IF NOT EXISTS capture_integrity(career TEXT NOT NULL,branch TEXT NOT NULL,sha TEXT NOT NULL,content_sha TEXT NOT NULL,origin TEXT NOT NULL,PRIMARY KEY(career,branch,sha))')
        conn.execute('CREATE TABLE IF NOT EXISTS capture_store_meta(key TEXT PRIMARY KEY,value TEXT NOT NULL)')
        marker=conn.execute("SELECT value FROM capture_store_meta WHERE key='integrity_schema'").fetchone()
        if marker is None:
            if conn.execute('SELECT COUNT(*) FROM capture_integrity').fetchone()[0]:
                raise ValueError('capture_integrity_migration_conflict')
            for career, branch, sha, day, scope, payload in conn.execute('SELECT career,branch,sha,game_date,scope,payload FROM captures'):
                origin='legacy_baseline'
                conn.execute('INSERT INTO capture_integrity VALUES(?,?,?,?,?)', (career, branch, sha, seal(career, branch, sha, day, scope, payload, origin), origin))
            conn.execute("INSERT INTO capture_store_meta VALUES('integrity_schema','2')")
        elif marker == ('1',):
            for career, branch, sha, day, scope, payload, _, _ in _migration_rows(conn):
                origin='legacy_baseline'
                conn.execute('UPDATE capture_integrity SET content_sha=?,origin=? WHERE career=? AND branch=? AND sha=?',
                             (seal(career, branch, sha, day, scope, payload, origin), origin, career, branch, sha))
            conn.execute("UPDATE capture_store_meta SET value='2' WHERE key='integrity_schema'")
        elif marker != ('2',):
            raise ValueError('capture_integrity_schema_unsupported')

def add(conn, career, branch, sha, day, scope, payload):
    origin='captured'
    conn.execute('INSERT INTO capture_integrity VALUES(?,?,?,?,?)', (career, branch, sha, seal(career, branch, sha, day, scope, payload, origin), origin))

def verify(conn, career, branch):
    rows=conn.execute('SELECT c.sha,c.game_date,c.scope,c.payload,i.content_sha,i.origin FROM captures c LEFT JOIN capture_integrity i ON c.career=i.career AND c.branch=i.branch AND c.sha=i.sha WHERE c.career=? AND c.branch=?', (career, branch)).fetchall()
    origins={origin:0 for origin in ORIGINS}
    for sha, day, scope, payload, expected, origin in rows:
        if origin not in origins or not isinstance(expected, str) or seal(career, branch, sha, day, scope, payload, origin) != expected:
            raise ValueError('capture_integrity_conflict')
        origins[origin] += 1
    count=conn.execute('SELECT COUNT(*) FROM capture_integrity WHERE career=? AND branch=?', (career, branch)).fetchone()[0]
    if count != len(rows):
        raise ValueError('capture_integrity_orphan')
    return origins
