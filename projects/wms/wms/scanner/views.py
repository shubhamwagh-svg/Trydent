import random

from dateutil.relativedelta import relativedelta
from django.http import StreamingHttpResponse
from django.utils import timezone
from .models import ListModel
from rest_framework import viewsets
from . import serializers
from utils.page import MyPageNumberPagination
from rest_framework.filters import OrderingFilter
from django_filters.rest_framework import DjangoFilterBackend
from .filter import Filter
from rest_framework.generics import RetrieveAPIView,GenericAPIView
from rest_framework.viewsets import ViewSetMixin
from rest_framework.response import Response
from rest_framework.exceptions import APIException
from utils.jwt import create_token, parse_payload
from utils.md5 import Md5


from stock.models import StockBinModel
from dn.models import DnListModel, DnDetailModel
from dn.serializers import DNListGetSerializer, DNDetailGetSerializer
from dn.filter import DnDetailFilter

class SannerDnDetailPickingListView(viewsets.ModelViewSet):
    """
        list:
            Response a data list（all）
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnDetailFilter


    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            if id is None:
                return DnDetailModel.objects.filter(openid=self.request.auth.openid, is_delete=False)
            else:
                return DnDetailModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        else:
            return DnDetailModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list', 'retrieve', 'destroy']:
            return serializers.SannerDnDetailPickingListGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

class ListViewSet(viewsets.ModelViewSet):
    """
        list:
            Response a data list（all）
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = Filter

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            if id is None:
                return ListModel.objects.filter(openid=self.request.auth.openid)
            else:
                return ListModel.objects.filter(openid=self.request.auth.openid, id=id)
        else:
            return ListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list']:
            return serializers.ListGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, *args, **kwargs):
        context = {}
        data = self.request.data
        process = data.get('process', '')
        if process:
            jwt_data = {
                        "data": data
                    }
            bar_code = Md5.md5(self.request.auth.openid + str(random.randint(10000, 99999)))
            code_data = create_token(jwt_data)
            ListModel.objects.create(openid=self.request.auth.openid, mode=str(process), code=code_data,
                                     bar_code=bar_code)
            context['bar_code'] = bar_code
            return Response(context)
        else:
            raise APIException({'detail': '请填入具体的流程名称'})
class SannerView(viewsets.ModelViewSet):
    """
        Retrieve:
            Response a data retrieve
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = Filter
    lookup_field = 'bar_code'
    def get_project(self):
        try:
            bar_code = self.kwargs['bar_code']
            return bar_code
        except:
            return None

    def get_queryset(self):
        bar_code = self.get_project()
        if self.request.user:
            if bar_code is None:
                return ListModel.objects.filter(openid=self.request.auth.openid)
            else:
                return ListModel.objects.filter(openid=self.request.auth.openid, bar_code=bar_code)
        else:
            return ListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['retrieve']:
            return serializers.ListGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def retrieve(self, request, *args, **kwargs):
        instance = self.get_object()
        serializer = self.get_serializer(instance)
        return Response(serializer.data)


import json
from goods.models import ListModel as Goods, BarcodeModel
from goods.serializers import GoodsGetSerializer

class UniversalScanView(viewsets.ViewSet):
    """
    POST /api/scan
    Request: {"scan_data": "raw data"}
    """
    def create(self, request):
        scan_data = request.data.get('scan_data')
        scan_image = request.data.get('scan_image') # Base64 image
        
        if not scan_data and not scan_image:
            raise APIException({"detail": "Scan data or image is required"})
            
        if scan_image:
            import base64
            from io import BytesIO
            from PIL import Image
            from pyzbar.pyzbar import decode
            
            try:
                if 'base64,' in scan_image:
                    scan_image = scan_image.split('base64,')[1]
                img_data = base64.b64decode(scan_image)
                img = Image.open(BytesIO(img_data))
                decoded_objects = decode(img)
                if not decoded_objects:
                    raise APIException({"detail": "No barcode or QR code found in image"})
                scan_data = decoded_objects[0].data.decode('utf-8')
            except Exception as e:
                raise APIException({"detail": f"Error decoding image: {str(e)}"})

        if not scan_data:
            raise APIException({"detail": "Scan data is required"})
        
        # 0. Check if this is a system URL or a raw bar_code from ListModel
        from .models import ListModel as ScanLog
        from utils.jwt import parse_payload
        
        sku = None
        serial_no = None
        batch = None
        expiry = None
        is_qr = False

        bar_code_token = None
        if 'bar_code=' in scan_data:
            try:
                bar_code_token = scan_data.split('bar_code=')[1].split('&')[0]
            except:
                pass
        else:
            # Maybe it's just the raw bar_code
            bar_code_token = scan_data

        if bar_code_token:
            scan_log = ScanLog.objects.filter(openid=request.auth.openid, bar_code=bar_code_token).first()
            if scan_log:
                try:
                    payload = parse_payload(scan_log.code)
                    # The payloads are usually {"data": {"goods_code": "...", ...}} or similar
                    inner_data = payload.get('data', {})
                    sku = inner_data.get('sku') or inner_data.get('goods_code')
                except:
                    # Fallback: If JWT parsing fails, check if the code itself is a raw SKU
                    if scan_log.mode == 'GOODS':
                        sku = scan_log.code
                    elif scan_log.mode == 'DN':
                        dn_code = scan_log.code
                        dn_obj = DnListModel.objects.filter(openid=request.auth.openid, dn_code=dn_code, is_delete=False).first()
                        if dn_obj:
                            dn_serializer = DNListGetSerializer(dn_obj)
                            dn_details = DnDetailModel.objects.filter(openid=request.auth.openid, dn_code=dn_code, is_delete=False)
                            detail_serializer = DNDetailGetSerializer(dn_details, many=True)
                            return Response({
                                "status": "success",
                                "scan_type": "DN",
                                "data": {
                                    "dn": dn_serializer.data,
                                    "details": detail_serializer.data
                                }
                            })
        
        # 1. Try to parse as JSON (QR Code) if not yet identified
        if not sku:
            try:
                qr_data = json.loads(scan_data)
                sku = qr_data.get('sku')
                serial_no = qr_data.get('serial_no')
                batch = qr_data.get('batch')
                expiry = qr_data.get('expiry')
                is_qr = True
            except (json.JSONDecodeError, TypeError):
                # 2. Treat as raw barcode (1D)
                # Look up in BarcodeModel first
                barcode_obj = BarcodeModel.objects.filter(openid=request.auth.openid, barcode_value=scan_data).first()
                if barcode_obj:
                    sku = barcode_obj.goods.sku
                else:
                    # Direct SKU or goods_code fallback
                    goods_obj = Goods.objects.filter(openid=request.auth.openid, sku=scan_data, is_delete=False).first()
                    if not goods_obj:
                        goods_obj = Goods.objects.filter(openid=request.auth.openid, goods_code=scan_data, is_delete=False).first()
                    
                    if goods_obj:
                        sku = goods_obj.sku or goods_obj.goods_code

        if not sku:
            raise APIException({"detail": "SKU not identified from scan data"})

        product = Goods.objects.filter(openid=request.auth.openid, sku=sku, is_delete=False).first()
        if not product:
            # Fallback to goods_code if sku is empty
            product = Goods.objects.filter(openid=request.auth.openid, goods_code=sku, is_delete=False).first()
            
        if not product:
            raise APIException({"detail": f"Product {sku} not found in master records"})

        if not product:
            raise APIException({"detail": f"Product {sku} not found in master records"})

        product_data = GoodsGetSerializer(product).data
        
        # Override with QR data if present
        if is_qr:
            try:
                qr_data = json.loads(scan_data)
                if qr_data.get('goods_type'):
                    product_data['goods_type'] = qr_data.get('goods_type')
                if qr_data.get('goods_image'):
                    product_data['goods_image'] = qr_data.get('goods_image')
            except:
                pass

        return Response({
            "status": "success",
            "data": {
                "product": product_data,
                "scan_type": "QR" if is_qr else "Barcode",
                "serial_no": serial_no,
                "batch": batch,
                "expiry": expiry
            }
        })

class GetJwtViewSet(viewsets.ModelViewSet):
    """
        list:
            Response a data list（all）
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = Filter

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            if id is None:
                return ListModel.objects.filter(openid=self.request.auth.openid)
            else:
                return ListModel.objects.filter(openid=self.request.auth.openid, id=id)
        else:
            return ListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list']:
            return serializers.ListGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, *args, **kwargs):
        data = self.request.data
        code_data = data.get('code', '')
        if code_data:
            results = parse_payload(code_data)
            return Response(results)
        else:
            raise APIException({'detail': '请提供正确的二维码code'})