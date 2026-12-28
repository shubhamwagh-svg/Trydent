from rest_framework import serializers
from .models import ReturnListModel, ReturnDetailModel, ReturnStatusLogModel
from goods.models import ListModel as goods_model

class ReturnListGetSerializer(serializers.ModelSerializer):
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')

    class Meta:
        model = ReturnListModel
        exclude = ['openid', 'is_delete', ]
        read_only_fields = ['id', 'create_time', 'update_time', ]

class ReturnListPostSerializer(serializers.ModelSerializer):
    openid = serializers.CharField(read_only=False, required=False, allow_blank=True)
    return_code = serializers.CharField(read_only=False, required=False, allow_blank=True)

    class Meta:
        model = ReturnListModel
        exclude = ['is_delete', ]
        read_only_fields = ['id', 'create_time', 'update_time', ]

from stock.models import StockListModel

class ReturnDetailGetSerializer(serializers.ModelSerializer):
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    update_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')
    unit_price = serializers.SerializerMethodField()
    total_price = serializers.SerializerMethodField()
    available_stock = serializers.SerializerMethodField()
    header_id = serializers.SerializerMethodField()

    def get_unit_price(self, obj):
        goods_obj = goods_model.objects.filter(goods_code=obj.goods_code, openid=obj.openid, is_delete=False).first()
        return goods_obj.goods_price if goods_obj else 0.0

    def get_total_price(self, obj):
        goods_obj = goods_model.objects.filter(goods_code=obj.goods_code, openid=obj.openid, is_delete=False).first()
        price = goods_obj.goods_price if goods_obj else 0.0
        return round(price * obj.goods_actual_qty, 2)

    def get_available_stock(self, obj):
        stock_obj = StockListModel.objects.filter(goods_code=obj.goods_code, openid=obj.openid).first()
        return stock_obj.can_order_stock if stock_obj else 0

    def get_header_id(self, obj):
        header = ReturnListModel.objects.filter(return_code=obj.return_code, openid=obj.openid).first()
        return header.id if header else None

    class Meta:
        model = ReturnDetailModel
        exclude = ['openid', 'is_delete', ]
        read_only_fields = ['id', 'create_time', 'update_time', ]

class ReturnDetailPostSerializer(serializers.ModelSerializer):
    openid = serializers.CharField(read_only=False, required=False, allow_blank=True)
    return_code = serializers.CharField(read_only=False, required=False, allow_blank=True)

    class Meta:
        model = ReturnDetailModel
        exclude = ['is_delete', ]
        read_only_fields = ['id', 'create_time', 'update_time', ]

class ReturnStatusLogSerializer(serializers.ModelSerializer):
    create_time = serializers.DateTimeField(read_only=True, format='%Y-%m-%d %H:%M:%S')

    class Meta:
        model = ReturnStatusLogModel
        exclude = ['openid', ]
        read_only_fields = ['id', 'create_time', ]
