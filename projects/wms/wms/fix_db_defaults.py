import os, django
os.environ.setdefault('DJANGO_SETTINGS_MODULE', 'greaterwms.settings')
django.setup()
from django.db import connection

cursor = connection.cursor()

# Find all columns without a default and that are NOT NULL, excluding primary keys
query = """
SELECT TABLE_NAME, COLUMN_NAME, COLUMN_TYPE 
FROM INFORMATION_SCHEMA.COLUMNS 
WHERE TABLE_SCHEMA = 'demo2' 
  AND COLUMN_DEFAULT IS NULL 
  AND IS_NULLABLE = 'NO'
  AND EXTRA != 'auto_increment'
  AND COLUMN_KEY != 'PRI';
"""
cursor.execute(query)
columns = cursor.fetchall()

print(f"Found {len(columns)} columns missing defaults. Fixing...")

for table, column, column_type in columns:
    # Set default based on data type
    if 'int' in column_type or 'decimal' in column_type or 'double' in column_type or 'float' in column_type:
        default_val = "0"
    elif 'date' in column_type or 'time' in column_type:
        try:
            cursor.execute(f"ALTER TABLE {table} MODIFY COLUMN {column} {column_type} NULL DEFAULT NULL;")
            print(f"Nullable Fixed: {table}.{column}")
        except Exception as e:
            print(f"Failed to fix dates: {table}.{column} - {repr(e)}")
        continue
    elif 'json' in column_type:
         print(f"Skipping JSON column: {table}.{column}")
         continue
    else:
        default_val = "''"
    
    try:
        alter_query = f"ALTER TABLE {table} MODIFY COLUMN {column} {column_type} NOT NULL DEFAULT {default_val};"
        cursor.execute(alter_query)
        print(f"Fixed string/num: {table}.{column}")
    except Exception as e:
        print(f"Failed to fix: {table}.{column} - {repr(e)}")

print("Done fixing database schemas.")
