from django.db import models

class ListModel(models.Model):
    mode = models.CharField(max_length=255, verbose_name="Request Mode")
    code = models.TextField(verbose_name="Request Code")
    bar_code = models.CharField(max_length=255, verbose_name="Bar Code")
    openid = models.CharField(max_length=255, verbose_name="Openid")
    create_time = models.DateTimeField(auto_now_add=True, verbose_name="Create Time")
    update_time = models.DateTimeField(auto_now=True, blank=True, null=True, verbose_name="Update Time")

    class Meta:
        db_table = 'scanner'
        verbose_name = 'Scanner'
        verbose_name_plural = "Scanner"
        ordering = ['-id']

class AuditLogModel(models.Model):
    user = models.CharField(max_length=255, verbose_name="User")
    action = models.CharField(max_length=255, verbose_name="Action")
    sku = models.CharField(max_length=255, verbose_name="SKU")
    serial_no = models.CharField(max_length=255, verbose_name="Serial Number", null=True, blank=True)
    reference_module = models.CharField(max_length=255, verbose_name="Reference Module") # Inbound, Outbound, Stock
    reference_id = models.CharField(max_length=255, verbose_name="Reference ID") # ASN code, DN code
    timestamp = models.DateTimeField(auto_now_add=True, verbose_name="Timestamp")
    openid = models.CharField(max_length=255, verbose_name="Openid")

    class Meta:
        db_table = 'auditlog'
        verbose_name = 'Audit Log'
        verbose_name_plural = "Audit Log"
        ordering = ['-timestamp']
