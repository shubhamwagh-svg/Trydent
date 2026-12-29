from django.db import models

class ReturnListModel(models.Model):
    return_code = models.CharField(max_length=255, verbose_name="Return Code")
    return_status = models.BigIntegerField(default=1, verbose_name="Return Status")
    total_weight = models.FloatField(default=0, verbose_name="Total Weight")
    total_volume = models.FloatField(default=0, verbose_name="Total Volume")
    total_cost = models.FloatField(default=0, verbose_name="Total Cost")
    total_qty = models.BigIntegerField(default=0, verbose_name="Total QTY")
    customer = models.CharField(max_length=255, verbose_name="Return Customer")
    original_dn_code = models.CharField(max_length=255, default='', verbose_name="Original DN Code")
    creater = models.CharField(max_length=255, verbose_name="Who Created")
    bar_code = models.CharField(max_length=255, verbose_name="Bar Code")
    openid = models.CharField(max_length=255, verbose_name="Openid")
    transportation_fee = models.JSONField(default=dict, verbose_name="Transportation Fee")
    remark = models.CharField(max_length=255, default='', verbose_name="Remark")
    is_delete = models.BooleanField(default=False, verbose_name='Delete Label')
    create_time = models.DateTimeField(auto_now_add=True, verbose_name="Create Time")
    update_time = models.DateTimeField(auto_now=True, blank=True, null=True, verbose_name="Update Time")

    class Meta:
        db_table = 'returnlist'
        verbose_name = 'Return List'
        verbose_name_plural = "Return List"
        ordering = ['-id']

class ReturnDetailModel(models.Model):
    return_code = models.CharField(max_length=255, verbose_name="Return Code")
    return_status = models.BigIntegerField(default=1, verbose_name="Return Status")
    customer = models.CharField(max_length=255, verbose_name="Return Customer")
    goods_code = models.CharField(max_length=255, verbose_name="Goods Code")
    goods_desc = models.CharField(max_length=255, verbose_name="Goods Description")
    goods_qty = models.BigIntegerField(default=0, verbose_name="Goods QTY")
    goods_actual_qty = models.BigIntegerField(default=0, verbose_name="Goods Actual QTY")
    goods_damage_qty = models.BigIntegerField(default=0, verbose_name="Goods damage QTY")
    goods_weight = models.FloatField(default=0, verbose_name="Goods Weight")
    goods_volume = models.FloatField(default=0, verbose_name="Goods Volume")
    goods_cost = models.FloatField(default=0, verbose_name="Goods Cost")
    reason_code = models.CharField(max_length=255, default='', verbose_name="Reason Code")
    creater = models.CharField(max_length=255, verbose_name="Who Created")
    openid = models.CharField(max_length=255, verbose_name="Openid")
    is_delete = models.BooleanField(default=False, verbose_name='Delete Label')
    create_time = models.DateTimeField(auto_now_add=True, verbose_name="Create Time")
    update_time = models.DateTimeField(auto_now=True, blank=True, null=True, verbose_name="Update Time")

    class Meta:
        db_table = 'returndetail'
        verbose_name = 'Return Detail'
        verbose_name_plural = "Return Detail"
        ordering = ['-id']

class ReturnStatusLogModel(models.Model):
    return_code = models.CharField(max_length=255, verbose_name="Return Code")
    from_status = models.BigIntegerField(default=0, verbose_name="From Status")
    to_status = models.BigIntegerField(default=0, verbose_name="To Status")
    creater = models.CharField(max_length=255, verbose_name="Who Created")
    openid = models.CharField(max_length=255, verbose_name="Openid")
    create_time = models.DateTimeField(auto_now_add=True, verbose_name="Create Time")

    class Meta:
        db_table = 'returnstatuslog'
        verbose_name = 'Return Status Log'
        verbose_name_plural = "Return Status Log"
        ordering = ['-id']
