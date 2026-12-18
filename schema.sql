CREATE TABLE IF NOT EXISTS users(
 id INTEGER PRIMARY KEY, login TEXT UNIQUE NOT NULL, salt BLOB NOT NULL, digest BLOB NOT NULL
);
CREATE TABLE IF NOT EXISTS accounts(
 id INTEGER PRIMARY KEY AUTOINCREMENT, owner INTEGER NOT NULL REFERENCES users,
 name TEXT NOT NULL, opening INTEGER NOT NULL CHECK(opening>=0),
 UNIQUE(owner,name), UNIQUE(owner,id)
);
CREATE TABLE IF NOT EXISTS categories(
 id INTEGER PRIMARY KEY AUTOINCREMENT, owner INTEGER NOT NULL REFERENCES users,
 name TEXT NOT NULL, kind TEXT NOT NULL CHECK(kind IN ('income','expense')),
 UNIQUE(owner,name,kind), UNIQUE(owner,id)
);
CREATE TABLE IF NOT EXISTS transactions(
 id INTEGER PRIMARY KEY AUTOINCREMENT, owner INTEGER NOT NULL REFERENCES users,
 account_id INTEGER NOT NULL, category_id INTEGER NOT NULL, day TEXT NOT NULL,
 amount INTEGER NOT NULL CHECK(amount>0), note TEXT NOT NULL,
 FOREIGN KEY(owner,account_id) REFERENCES accounts(owner,id),
 FOREIGN KEY(owner,category_id) REFERENCES categories(owner,id)
);
CREATE INDEX IF NOT EXISTS period ON transactions(owner,day);
CREATE VIEW IF NOT EXISTS ledger AS
 SELECT t.*, c.kind, c.name AS category,
 CASE c.kind WHEN 'expense' THEN -amount ELSE amount END AS delta
 FROM transactions t JOIN categories c ON t.category_id=c.id;
CREATE VIEW IF NOT EXISTS balances AS
 SELECT a.*, opening+COALESCE(SUM(delta),0) AS balance
 FROM accounts a LEFT JOIN ledger l ON a.id=l.account_id GROUP BY a.id;
CREATE TABLE IF NOT EXISTS budgets(
 id INTEGER PRIMARY KEY AUTOINCREMENT, owner INTEGER NOT NULL REFERENCES users,
 category_id INTEGER NOT NULL, month TEXT NOT NULL, cap INTEGER NOT NULL CHECK(cap>0),
 FOREIGN KEY(owner,category_id) REFERENCES categories(owner,id),
 UNIQUE(owner,category_id,month)
);
