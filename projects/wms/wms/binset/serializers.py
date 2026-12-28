from rest_framework import serializers
from .models import ListModel
from utils import datasolve
from stock.models import StockBinModel
from goods.models import ListModel as Goods
from binsize.models import ListModel as BinSize
from django.db.models import Sum

class ScannerBinsetTagGetSerializer(serializers.ModelSerializer):
    bin_name = serializers.CharField(read_only=True, required=False)
    bin_size = serializers.CharField(read_only=True, required=False)
    bin_property = serializers.CharField(read_only=True, required=False)
    empty_label = serializers.BooleanField(read_only=True, required=False)
    creater = serializers.CharField(read_only=True, required=False)
    bar_code = serializers.CharField(read_only=True, required=False)
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    stock_info = serializers.SerializerMethodField()
    class Meta:
        model = ListModel
        exclude = ['openid', 'is_delete', ]
        read_only_fields = ['id', ]

    def get_stock_info(self, obj):
        openid = obj.openid
        bin_name = obj.bin_name
        stock_bins = StockBinModel.objects.filter(openid=openid, bin_name=bin_name)
        
        goods_list = []
        total_qty = 0
        total_volume = 0
        
        for stock in stock_bins:
            total_qty += stock.goods_qty
            goods_list.append({
                'goods_code': stock.goods_code,
                'goods_qty': stock.goods_qty
            })
            
            # Calculate volume
            goods = Goods.objects.filter(openid=openid, goods_code=stock.goods_code, is_delete=False).order_by('-update_time').first()
            if goods:
                 vol = goods.unit_volume
                 # Normalize to mm3 if vol seems to be in m3 (e.g., < 100)
                 if vol > 0 and vol < 100:
                     vol = vol * 1000000000
                 elif vol == 0:
                     vol = goods.goods_w * goods.goods_d * goods.goods_h
                 
                 total_volume += vol * stock.goods_qty

        # Get Bin Size Volume
        bin_volume = 0
        bin_size_obj = BinSize.objects.filter(openid=openid, bin_size=obj.bin_size, is_delete=False).order_by('-update_time').first()
        if bin_size_obj:
            bin_volume = bin_size_obj.bin_size_w * bin_size_obj.bin_size_d * bin_size_obj.bin_size_h
            
        capacity_usage = 0
        if bin_volume > 0:
            capacity_usage = round((total_volume / bin_volume) * 100, 2)
            if capacity_usage > 100:
                capacity_usage = 100.0
            return {
                'goods_list': goods_list,
                'total_qty': total_qty,
                'capacity_usage': f"{capacity_usage}%"
            }
        else:
             return {
                'goods_list': goods_list,
                'total_qty': total_qty,
                'capacity_usage': "N/A"
            }


class BinsetGetSerializer(serializers.ModelSerializer):
    bin_name = serializers.CharField(read_only=True, required=False)
    bin_size = serializers.CharField(read_only=True, required=False)
    bin_property = serializers.CharField(read_only=True, required=False)
    empty_label = serializers.BooleanField(read_only=True, required=False)
    creater = serializers.CharField(read_only=True, required=False)
    bar_code = serializers.CharField(read_only=True, required=False)
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    stock_info = serializers.SerializerMethodField()

    class Meta:
        model = ListModel
        exclude = ['openid', 'is_delete', ]
        read_only_fields = ['id', ]

    def get_stock_info(self, obj):
        openid = obj.openid
        bin_name = obj.bin_name
        stock_bins = StockBinModel.objects.filter(openid=openid, bin_name=bin_name)
        
        goods_list = []
        total_qty = 0
        total_volume = 0
        
        for stock in stock_bins:
            total_qty += stock.goods_qty
            goods_list.append({
                'goods_code': stock.goods_code,
                'goods_qty': stock.goods_qty
            })
            
            # Calculate volume
            goods = Goods.objects.filter(openid=openid, goods_code=stock.goods_code, is_delete=False).order_by('-update_time').first()
            if goods:
                 vol = goods.unit_volume
                 # Normalize to mm3 if vol seems to be in m3 (e.g., < 100)
                 if vol > 0 and vol < 100:
                     vol = vol * 1000000000
                 elif vol == 0:
                     vol = goods.goods_w * goods.goods_d * goods.goods_h
                 
                 total_volume += vol * stock.goods_qty

        # Get Bin Size Volume
        bin_volume = 0
        bin_size_obj = BinSize.objects.filter(openid=openid, bin_size=obj.bin_size, is_delete=False).order_by('-update_time').first()
        if bin_size_obj:
            bin_volume = bin_size_obj.bin_size_w * bin_size_obj.bin_size_d * bin_size_obj.bin_size_h
            
        capacity_usage = 0
        if bin_volume > 0:
            capacity_usage = round((total_volume / bin_volume) * 100, 2)
            if capacity_usage > 100:
                capacity_usage = 100.0
            return {
                'goods_list': goods_list,
                'total_qty': total_qty,
                'capacity_usage': f"{capacity_usage}%"
            }
        else:
             return {
                'goods_list': goods_list,
                'total_qty': total_qty,
                'capacity_usage': "N/A"
            }

class BinsetPostSerializer(serializers.ModelSerializer):
    openid = serializers.CharField(read_only=False, required=False, validators=[datasolve.openid_validate])
    bin_name = serializers.CharField(read_only=False,  required=True, validators=[datasolve.data_validate])
    bin_size = serializers.CharField(read_only=False, required=True, validators=[datasolve.data_validate])
    bin_property = serializers.CharField(read_only=False, required=True, validators=[datasolve.data_validate])
    bar_code = serializers.CharField(read_only=False, required=True)
    creater = serializers.CharField(read_only=False, required=True, validators=[datasolve.data_validate])
    class Meta:
        model = ListModel
        exclude = ['is_delete', ]
        read_only_fields = ['id', 'create_time', 'update_time', ]

class BinsetUpdateSerializer(serializers.ModelSerializer):
    bin_name = serializers.CharField(read_only=True, required=False)
    bin_size = serializers.CharField(read_only=False, required=True, validators=[datasolve.data_validate])
    bin_property = serializers.CharField(read_only=True, required=False)
    creater = serializers.CharField(read_only=False, required=True, validators=[datasolve.data_validate])
    bar_code = serializers.CharField(read_only=False, required=False)
    class Meta:
        model = ListModel
        exclude = ['openid', 'is_delete', ]
        read_only_fields = ['id', 'create_time', 'update_time', ]

class BinsetPartialUpdateSerializer(serializers.ModelSerializer):
    bin_name = serializers.CharField(read_only=False, required=False, validators=[datasolve.data_validate])
    bin_size = serializers.CharField(read_only=False, required=False, validators=[datasolve.data_validate])
    bin_property = serializers.CharField(read_only=False, required=False, validators=[datasolve.data_validate])
    creater = serializers.CharField(read_only=False, required=False, validators=[datasolve.data_validate])
    class Meta:
        model = ListModel
        exclude = ['openid', 'is_delete', ]
        read_only_fields = ['id', 'create_time', 'update_time', ]

class FileRenderSerializer(serializers.ModelSerializer):
    bin_name = serializers.CharField(read_only=False, required=False)
    bin_size = serializers.CharField(read_only=False, required=False)
    bin_property = serializers.CharField(read_only=False, required=False)
    empty_label = serializers.BooleanField(read_only=False, required=False)
    creater = serializers.CharField(read_only=False, required=False)
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')

    class Meta:
        model = ListModel
        ref_name = 'BinSetFileRenderSerializer'
        exclude = ['openid', 'is_delete', ]
