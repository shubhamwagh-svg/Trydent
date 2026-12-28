from django.db import migrations, models
import django.db.models.deletion

class Migration(migrations.Migration):

    dependencies = [
        ('goods', '0003_listmodel_good_image'),
    ]

    operations = [
        migrations.CreateModel(
            name='BarcodeModel',
            fields=[
                ('id', models.BigAutoField(auto_created=True, primary_key=True, serialize=False, verbose_name='ID')),
                ('barcode_value', models.CharField(max_length=255, unique=True, verbose_name='Barcode Value')),
                ('barcode_type', models.CharField(default='1D', max_length=50, verbose_name='Barcode Type')),
                ('openid', models.CharField(max_length=255, verbose_name='Openid')),
                ('create_time', models.DateTimeField(auto_now_add=True, verbose_name='Create Time')),
                ('update_time', models.DateTimeField(auto_now=True, null=True, verbose_name='Update Time')),
                ('goods', models.ForeignKey(on_delete=django.db.models.deletion.CASCADE, related_name='barcodes', to='goods.listmodel')),
            ],
            options={
                'verbose_name': 'Barcode',
                'verbose_name_plural': 'Barcode',
                'db_table': 'barcode',
                'ordering': ['-id'],
            },
        ),
    ]
