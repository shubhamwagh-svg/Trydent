import pg from 'pg';
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

const rdsHost = 'prosperdb.cp0cqi6a67nc.us-east-1.rds.amazonaws.com';
const rdsUser = 'postgres';
const rdsPassword = 'Wata8GtCLLsP';
const rdsPort = 5432;
const dbName = 'opentms_db';

console.log(`Connecting to AWS RDS PostgreSQL at ${rdsHost}:${rdsPort}...`);

async function main() {
  // 1. Connect to default 'postgres' database to ensure opentms_db exists
  const rootClient = new pg.Client({
    host: rdsHost,
    port: rdsPort,
    user: rdsUser,
    password: rdsPassword,
    database: 'postgres',
    ssl: { rejectUnauthorized: false }
  });

  try {
    await rootClient.connect();
    console.log("Connected to AWS RDS default 'postgres' database.");
    await rootClient.query(`CREATE DATABASE ${dbName};`);
    console.log(`✅ SUCCESS! Created database '${dbName}' on AWS RDS.`);
  } catch (err) {
    if (err.code === '42P04') {
      console.log(`Database '${dbName}' already exists on AWS RDS.`);
    } else {
      console.log("Database creation notice:", err.message);
    }
  } finally {
    await rootClient.end().catch(() => {});
  }

  // 2. Connect to opentms_db on AWS RDS and execute DDL & Seed scripts
  const dbClient = new pg.Client({
    host: rdsHost,
    port: rdsPort,
    user: rdsUser,
    password: rdsPassword,
    database: dbName,
    ssl: { rejectUnauthorized: false }
  });

  try {
    await dbClient.connect();
    console.log(`Connected to '${dbName}' on AWS RDS PostgreSQL.`);

    const v1Path = path.join(__dirname, 'src/main/resources/db/migration/V1__initial_schema.sql');
    const v2Path = path.join(__dirname, 'src/main/resources/db/migration/V2__seed_demo_data.sql');

    if (fs.existsSync(v1Path)) {
      const v1Sql = fs.readFileSync(v1Path, 'utf8');
      console.log("Executing V1__initial_schema.sql on AWS RDS...");
      await dbClient.query(v1Sql);
      console.log("✅ V1 Schema Migration completed on AWS RDS!");
    }

    if (fs.existsSync(v2Path)) {
      const v2Sql = fs.readFileSync(v2Path, 'utf8');
      console.log("Executing V2__seed_demo_data.sql on AWS RDS...");
      await dbClient.query(v2Sql);
      console.log("✅ V2 Data Seed completed on AWS RDS!");
    }
  } catch (err) {
    console.error("AWS RDS Schema Execution Error:", err.message);
  } finally {
    await dbClient.end().catch(() => {});
  }
}

main().catch(console.error);
