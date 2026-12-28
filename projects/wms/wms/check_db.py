import os, django
os.environ.setdefault('DJANGO_SETTINGS_MODULE', 'greaterwms.settings')
django.setup()
from django.db import connection

cursor = connection.cursor()
cursor.execute("SELECT TABLE_NAME, COLUMN_NAME, COLUMN_DEFAULT, IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS WHERE COLUMN_NAME IN ('batch_number', 'mfg_date', 'expiry_date', 'qc_status') AND TABLE_SCHEMA = 'demo2';")
print("TABLES WITH new columns:")
for row in cursor.fetchall():
    print(row)
