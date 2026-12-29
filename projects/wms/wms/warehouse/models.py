from django.db import models
from staff.models import ListModel as Staff

class ListModel(models.Model):
    warehouse_name = models.CharField(max_length=255, verbose_name="Warehouse Name")
    warehouse_city = models.CharField(max_length=255, verbose_name="Warehouse City")
    warehouse_address = models.CharField(max_length=255, verbose_name="Warehouse Address")
    warehouse_contact = models.CharField(max_length=255, verbose_name="Warehouse Contact")
    warehouse_manager = models.CharField(max_length=255, verbose_name="Warehouse Manager")
    creater = models.CharField(max_length=255, verbose_name="Who Created")
    openid = models.CharField(max_length=255, verbose_name="Openid")
    is_delete = models.BooleanField(default=False, verbose_name='Delete Label')
    create_time = models.DateTimeField(auto_now_add=True, verbose_name="Create Time")
    update_time = models.DateTimeField(auto_now=True, blank=True, null=True, verbose_name="Update Time")

    class Meta:
        db_table = 'warehouse'
        verbose_name = 'Warehouse'
        verbose_name_plural = "Warehouse"
        ordering = ['-id']

class WarehouseStaff(models.Model):
    warehouse = models.ForeignKey(ListModel, on_delete=models.CASCADE, verbose_name="Warehouse")
    staff = models.ForeignKey(Staff, on_delete=models.CASCADE, verbose_name="Staff")
    openid = models.CharField(max_length=255, verbose_name="Openid")
    creater = models.CharField(max_length=255, verbose_name="Who Created")
    is_delete = models.BooleanField(default=False, verbose_name='Delete Label')
    create_time = models.DateTimeField(auto_now_add=True, verbose_name="Create Time")
    update_time = models.DateTimeField(auto_now=True, blank=True, null=True, verbose_name="Update Time")

    class Meta:
        db_table = 'warehouse_staff'
        verbose_name = 'Warehouse Staff'
        verbose_name_plural = "Warehouse Staff"
        ordering = ['-id']