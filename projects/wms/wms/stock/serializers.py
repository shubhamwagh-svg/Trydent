from rest_framework import serializers
from .models import StockListModel, StockBinModel
from utils import datasolve

class StockListGetSerializer(serializers.ModelSerializer):
    goods_code = serializers.CharField(read_only=True, required=False)
    goods_desc = serializers.CharField(read_only=True, required=False)
    goods_qty = serializers.SerializerMethodField()
    can_order_stock = serializers.SerializerMethodField()

    def get_goods_qty(self, obj):
        return obj.onhand_stock + obj.picked_stock + obj.asn_stock + obj.pre_load_stock + obj.pre_sort_stock + obj.sorted_stock + obj.rn_stock

    def get_can_order_stock(self, obj):
        can_order = obj.onhand_stock - obj.damage_stock - obj.inspect_stock - obj.hold_stock - obj.ordered_stock - obj.pick_stock
        return max(0, can_order)

    onhand_stock = serializers.IntegerField(read_only=True, required=False)
    inspect_stock = serializers.IntegerField(read_only=True, required=False)
    hold_stock = serializers.IntegerField(read_only=True, required=False)
    damage_stock = serializers.IntegerField(read_only=True, required=False)
    asn_stock = serializers.IntegerField(read_only=True, required=False)
    dn_stock = serializers.IntegerField(read_only=True, required=False)
    pre_load_stock = serializers.IntegerField(read_only=True, required=False)
    pre_sort_stock = serializers.IntegerField(read_only=True, required=False)
    sorted_stock = serializers.IntegerField(read_only=True, required=False)
    pick_stock = serializers.IntegerField(read_only=True, required=False)
    picked_stock = serializers.IntegerField(read_only=True, required=False)
    back_order_stock = serializers.IntegerField(read_only=True, required=False)
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')

    class Meta:
        model = StockListModel
        exclude = ['openid']
        read_only_fields = ['id']

class StockBinGetSerializer(serializers.ModelSerializer):
    bin_name = serializers.CharField(read_only=True, required=False)
    goods_code = serializers.CharField(read_only=True, required=False)
    goods_desc = serializers.CharField(read_only=True, required=False)
    goods_qty = serializers.IntegerField(read_only=True, required=False)
    pick_qty = serializers.IntegerField(read_only=True, required=False)
    picked_qty = serializers.IntegerField(read_only=True, required=False)
    bin_size = serializers.CharField(read_only=True, required=False)
    bin_property = serializers.CharField(read_only=True, required=False)
    qty = serializers.SerializerMethodField()
    t_code = serializers.CharField(read_only=True, required=False)
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')

    class Meta:
        model = StockBinModel
        exclude = ['openid', ]
        read_only_fields = ['id', 'create_time', 'update_time', ]

    def get_qty(self, obj):
        return 0

class StockBinPostSerializer(serializers.ModelSerializer):
    openid = serializers.CharField(read_only=False, required=False, validators=[datasolve.openid_validate])
    bin_name = serializers.CharField(read_only=True, required=False, validators=[datasolve.data_validate])
    move_to_bin = serializers.CharField(read_only=True, required=False, validators=[datasolve.data_validate])
    move_qty = serializers.CharField(read_only=True, required=False, validators=[datasolve.data_validate])

    class Meta:
        model = StockBinModel
        exclude = []
        read_only_fields = ['id', 'openid', 'create_time', 'update_time', ]

class FileBinListRenderSerializer(serializers.ModelSerializer):
    bin_name = serializers.CharField(read_only=False, required=False)
    goods_code = serializers.CharField(read_only=False, required=False)
    goods_desc = serializers.CharField(read_only=False, required=False)
    goods_qty = serializers.IntegerField(read_only=False, required=False)
    pick_qty = serializers.IntegerField(read_only=False, required=False)
    picked_qty = serializers.IntegerField(read_only=False, required=False)
    bin_size = serializers.CharField(read_only=False, required=False)
    bin_property = serializers.CharField(read_only=False, required=False)
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')

    class Meta:
        model = StockBinModel
        ref_name = 'StockFileBinListRenderSerializer'
        exclude = ['openid', ]

class FileListRenderSerializer(serializers.ModelSerializer):
    goods_code = serializers.CharField(read_only=True, required=False)
    goods_desc = serializers.CharField(read_only=True, required=False)
    goods_qty = serializers.SerializerMethodField()
    can_order_stock = serializers.SerializerMethodField()

    def get_goods_qty(self, obj):
        return obj.onhand_stock + obj.picked_stock + obj.asn_stock + obj.pre_load_stock + obj.pre_sort_stock + obj.sorted_stock + obj.rn_stock

    def get_can_order_stock(self, obj):
        can_order = obj.onhand_stock - obj.damage_stock - obj.inspect_stock - obj.hold_stock - obj.ordered_stock - obj.pick_stock
        return max(0, can_order)

    onhand_stock = serializers.IntegerField(read_only=True, required=False)
    inspect_stock = serializers.IntegerField(read_only=True, required=False)
    hold_stock = serializers.IntegerField(read_only=True, required=False)
    damage_stock = serializers.IntegerField(read_only=True, required=False)
    asn_stock = serializers.IntegerField(read_only=True, required=False)
    dn_stock = serializers.IntegerField(read_only=True, required=False)
    pre_load_stock = serializers.IntegerField(read_only=True, required=False)
    pre_sort_stock = serializers.IntegerField(read_only=True, required=False)
    sorted_stock = serializers.IntegerField(read_only=True, required=False)
    pick_stock = serializers.IntegerField(read_only=True, required=False)
    picked_stock = serializers.IntegerField(read_only=True, required=False)
    back_order_stock = serializers.IntegerField(read_only=True, required=False)
    rn_stock = serializers.IntegerField(read_only=True, required=False)
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')

    class Meta:
        model = StockListModel
        ref_name = 'StockFileListRenderSerializer'
        exclude = ['openid', ]

from .models import SerialInventoryModel
class SerialInventorySerializer(serializers.ModelSerializer):
    class Meta:
        model = SerialInventoryModel
        exclude = ['openid']
        read_only_fields = ['id', 'create_time', 'update_time']
