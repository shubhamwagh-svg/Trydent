import pg from 'pg';

const client = new pg.Client({
  host: 'localhost',
  port: 5432,
  user: 'postgres',
  password: 'postgres',
  database: 'postgres'
});

async function main() {
  try {
    await client.connect();
    console.log("Connected to PostgreSQL default database 'postgres'.");
    await client.query("CREATE DATABASE opentms_db;");
    console.log("✅ SUCCESS! Database 'opentms_db' created in PostgreSQL!");
  } catch (err) {
    if (err.code === '42P04') {
      console.log("✅ Database 'opentms_db' already exists in PostgreSQL!");
    } else {
      console.error("PostgreSQL Creation Error:", err.message);
    }
  } finally {
    await client.end();
  }
}

main();
