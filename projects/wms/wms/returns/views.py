from rest_framework import viewsets
from .models import ReturnListModel, ReturnDetailModel, ReturnStatusLogModel
from . import serializers
from utils.page import MyPageNumberPagination
from utils.fbmsg import FBMsg
from utils.md5 import Md5
from rest_framework.filters import OrderingFilter
from django_filters.rest_framework import DjangoFilterBackend
from rest_framework.response import Response
from rest_framework.exceptions import APIException
from django.db.models import Q
from django.utils import timezone
from stock.models import StockListModel as stocklist, StockBinModel as stockbin
from goods.models import ListModel as goods
from customer.models import ListModel as customer
from staff.models import ListModel as staff
from warehouse.models import ListModel as warehouse
from binset.models import ListModel as binset
from dn.models import DnDetailModel
from utils.stock_utils import check_bin_capacity

from scanner.models import ListModel as scanner

def log_status_change(return_code, from_status, to_status, request):
    staff_obj = staff.objects.filter(openid=request.auth.openid, staff_name=request.user.username).first()
    staff_name = staff_obj.staff_name if staff_obj else request.user.username
    ReturnStatusLogModel.objects.create(
        return_code=return_code,
        from_status=from_status,
        to_status=to_status,
        creater=staff_name,
        openid=request.auth.openid
    )

class ReturnListViewSet(viewsets.ModelViewSet):
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filterset_fields = {
        "return_code": ["exact", "icontains"],
        "customer": ["exact", "icontains"],
        "return_status": ["exact", "in"]
    }


    def get_queryset(self):
        if self.request.user:
            return ReturnListModel.objects.filter(openid=self.request.auth.openid, is_delete=False)
        else:
            return ReturnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list', 'retrieve', 'destroy']:
            return serializers.ReturnListGetSerializer
        elif self.action in ['create', 'update', 'partial_update']:
            return serializers.ReturnListPostSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, *args, **kwargs):
        data = self.request.data
        data['openid'] = self.request.auth.openid
        
        staff_obj = staff.objects.filter(openid=self.request.auth.openid, staff_name=self.request.user.username).first()
        staff_name = staff_obj.staff_name if staff_obj else self.request.user.username
        data['creater'] = staff_name
        
        order_day = str(timezone.now().strftime('%Y%m%d'))
        qs_set = ReturnListModel.objects.filter(openid=self.request.auth.openid)
        if len(qs_set) > 0:
            last_code = qs_set.order_by('-id').first().return_code
            if last_code[3:11] == order_day:
                order_create_no = str(int(last_code[11:]) + 1)
                data['return_code'] = 'RET' + order_day + order_create_no
            else:
                data['return_code'] = 'RET' + order_day + '1'
        else:
            data['return_code'] = 'RET' + order_day + '1'
        data['bar_code'] = Md5.md5(data['return_code'])
        data['return_status'] = 1 # Requested
        serializer = self.get_serializer(data=data)
        serializer.is_valid(raise_exception=True)
        serializer.save()
        scanner.objects.create(openid=self.request.auth.openid, mode="RETURN", code=data['return_code'], bar_code=data['bar_code'])
        log_status_change(data['return_code'], 0, 1, self.request)
        headers = self.get_success_headers(serializer.data)
        return Response(serializer.data, status=200, headers=headers)

class ReturnDetailViewSet(viewsets.ModelViewSet):
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filterset_fields = {
        "return_code": ["exact", "icontains"],
        "goods_code": ["exact", "icontains"],
        "return_status": ["exact", "in"]
    }

    def get_queryset(self):
        if self.request.user:
            return ReturnDetailModel.objects.filter(openid=self.request.auth.openid, is_delete=False)
        else:
            return ReturnDetailModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list', 'retrieve']:
            return serializers.ReturnDetailGetSerializer
        elif self.action in ['create']:
            return serializers.ReturnDetailPostSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, *args, **kwargs):
        data = self.request.data
        staff_obj = staff.objects.filter(openid=self.request.auth.openid, staff_name=self.request.user.username).first()
        staff_name = staff_obj.staff_name if staff_obj else self.request.user.username
        
        return_code = data.get('return_code', '')
        if not return_code:
            raise APIException({"detail": "Missing return_code in request data"})
            
        post_data_list = []
        goods_codes = data.get('goods_code', [])
        goods_qtys = data.get('goods_qty', [])
        reason_codes = data.get('reason_code', ['Customer Choice'] * len(goods_codes))
        
        total_qty = 0
        
        # DN Validation Logic
        dn_details = None
        return_list_obj = ReturnListModel.objects.filter(openid=self.request.auth.openid, return_code=return_code, is_delete=False).first()
        if return_list_obj and return_list_obj.original_dn_code:
            dn_details = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=return_list_obj.original_dn_code, is_delete=False)

        for i in range(len(goods_codes)):
            if dn_details:
                dn_item = dn_details.filter(goods_code=str(goods_codes[i])).first()
                if not dn_item:
                    raise APIException({"detail": f"Item {goods_codes[i]} was not part of the original dispatch {return_list_obj.original_dn_code}"})
                if int(goods_qtys[i]) > dn_item.delivery_actual_qty:
                    raise APIException({"detail": f"Return quantity for {goods_codes[i]} exceeds original dispatch quantity ({dn_item.delivery_actual_qty})"})

            goods_detail = goods.objects.filter(openid=self.request.auth.openid, goods_code=str(goods_codes[i]), is_delete=False).first()
            if not goods_detail:
                raise APIException({"detail": f"Product {goods_codes[i]} not found"})
            
            check_data = ReturnDetailModel(
                openid=self.request.auth.openid,
                return_code=str(return_code),
                customer=str(data.get('customer', '')),
                goods_code=str(goods_codes[i]),
                goods_desc=goods_detail.goods_desc,
                goods_qty=int(goods_qtys[i]),
                goods_weight=round(goods_detail.goods_weight * int(goods_qtys[i]) / 1000, 4),
                goods_volume=round(goods_detail.unit_volume * int(goods_qtys[i]), 4),
                goods_cost=round(goods_detail.goods_cost * int(goods_qtys[i]), 2),
                reason_code=reason_codes[i],
                creater=staff_name
            )
            post_data_list.append(check_data)
            total_qty += int(goods_qtys[i])
        
        if post_data_list:
            ReturnDetailModel.objects.bulk_create(post_data_list)
            # Update Total Qty in Header
            ReturnListModel.objects.filter(return_code=return_code, openid=self.request.auth.openid).update(total_qty=total_qty)
            # Update RN Stock in Inventory
            for item in post_data_list:
                stock_obj = stocklist.objects.filter(goods_code=item.goods_code, openid=self.request.auth.openid).first()
                if stock_obj:
                    stock_obj.rn_stock += item.goods_qty
                    stock_obj.save()
            
        return Response({"detail": "success"}, status=200)

class ReturnApproveViewSet(viewsets.ModelViewSet):
    """Status 1 -> 2 (Requested -> Approved)"""
    def create(self, request, pk):
        qs = ReturnListModel.objects.filter(id=pk, openid=self.request.auth.openid, return_status=1, is_delete=False).first()
        if not qs:
            raise APIException({"detail": "Return order not found or status is not Requested"})
        qs.return_status = 2
        ReturnDetailModel.objects.filter(return_code=qs.return_code, openid=self.request.auth.openid, is_delete=False).update(return_status=2)
        qs.save()
        log_status_change(qs.return_code, 1, 2, self.request)
        return Response({"detail": "Approved"}, status=200)

class ReturnRejectViewSet(viewsets.ModelViewSet):
    """Status 1 -> 6 (Requested -> Rejected)"""
    def create(self, request, pk):
        qs = ReturnListModel.objects.filter(id=pk, openid=self.request.auth.openid, return_status=1, is_delete=False).first()
        if not qs:
            raise APIException({"detail": "Return order not found or status is not Requested"})
        qs.return_status = 6
        ReturnDetailModel.objects.filter(return_code=qs.return_code, openid=self.request.auth.openid, is_delete=False).update(return_status=6)
        qs.save()
        details = ReturnDetailModel.objects.filter(return_code=qs.return_code, openid=self.request.auth.openid, is_delete=False)
        for detail in details:
            stock_obj = stocklist.objects.filter(goods_code=detail.goods_code, openid=self.request.auth.openid).first()
            if stock_obj:
                stock_obj.rn_stock -= detail.goods_qty
                stock_obj.save()
        log_status_change(qs.return_code, 1, 6, self.request)
        return Response({"detail": "Rejected"}, status=200)

class ReturnArrivalViewSet(viewsets.ModelViewSet):
    """Status 2 -> 3 (Approved -> Arrived)"""
    def create(self, request, pk):
        qs = ReturnListModel.objects.filter(id=pk, openid=self.request.auth.openid, return_status=2, is_delete=False).first()
        if not qs:
            raise APIException({"detail": "Return order not found or status is not Approved"})
        
        qs.return_status = 3
        ReturnDetailModel.objects.filter(return_code=qs.return_code, openid=self.request.auth.openid, is_delete=False).update(return_status=3)
        # details = ReturnDetailModel.objects.filter(return_code=qs.return_code, openid=self.request.auth.openid, is_delete=False)
        # for detail in details:
        #     stock_obj = stocklist.objects.filter(goods_code=detail.goods_code, openid=self.request.auth.openid).first()
        #     if stock_obj:
        #         stock_obj.inspect_stock += detail.goods_qty
        #         stock_obj.save()
        #     detail.return_status = 3
        #     detail.save()
        qs.save()
        log_status_change(qs.return_code, 2, 3, self.request)
        return Response({"detail": "Arrived"}, status=200)

class ReturnInspectionViewSet(viewsets.ModelViewSet):
    """Status 3 -> 4 (Arrived -> Inspecting)"""
    def create(self, request, pk):
        qs = ReturnListModel.objects.filter(id=pk, openid=self.request.auth.openid, return_status=3, is_delete=False).first()
        if not qs:
            raise APIException({"detail": "Return order not found or status is not Arrived"})
        
        qs.return_status = 4
        # ReturnDetailModel.objects.filter(return_code=qs.return_code, openid=self.request.auth.openid, is_delete=False).update(return_status=4)
        details = ReturnDetailModel.objects.filter(return_code=qs.return_code, openid=self.request.auth.openid, is_delete=False)
        for detail in details:
            stock_obj = stocklist.objects.filter(goods_code=detail.goods_code, openid=self.request.auth.openid).first()
            if stock_obj:
                stock_obj.inspect_stock += detail.goods_qty
                stock_obj.rn_stock -= detail.goods_qty
                stock_obj.save()
            detail.return_status = 4
            detail.save()
        qs.save()
        log_status_change(qs.return_code, 3, 4, self.request)
        return Response({"detail": "Inspecting"}, status=200)

class ReturnPutawayViewSet(viewsets.ModelViewSet):
    """Status 4 -> 5 (Inspecting -> Completed)"""
    def create(self, request, pk):
        qs = ReturnListModel.objects.filter(id=pk, openid=self.request.auth.openid, return_status=4, is_delete=False).first()
        if not qs:
            raise APIException({"detail": "Return order not found or status is not Inspecting"})
        
        data = self.request.data 
        details = ReturnDetailModel.objects.filter(return_code=qs.return_code, openid=self.request.auth.openid, is_delete=False)
        
        for detail in details:
            actual_qty = detail.goods_qty 
            damage_qty = 0
            good_bins = []
            damage_bins = []
            
            if 'goodsData' in data:
                for item in data['goodsData']:
                    if item.get('goods_code') == detail.goods_code:
                        actual_qty = int(item.get('actual_qty', detail.goods_qty))
                        damage_qty = int(item.get('damage_qty', 0))
                        good_bins = item.get('good_bins', [])
                        damage_bins = item.get('damage_bins', [])
            
            detail.goods_actual_qty = actual_qty
            detail.goods_damage_qty = damage_qty
            detail.return_status = 5
            detail.save()
            
            stock_obj = stocklist.objects.filter(goods_code=detail.goods_code, openid=self.request.auth.openid).first()
            if stock_obj:
                stock_obj.inspect_stock -= detail.goods_qty
                stock_obj.onhand_stock += actual_qty
                stock_obj.can_order_stock += (actual_qty - damage_qty)
                stock_obj.damage_stock += damage_qty
                stock_obj.save()
            
            # Handle Bin Allocation
            for gb in good_bins:
                check_bin_capacity(self.request.auth.openid, gb['bin_name'], detail.goods_code, int(gb['qty']))
                bin_obj = binset.objects.filter(openid=self.request.auth.openid, bin_name=gb['bin_name'], is_delete=False).first()
                if bin_obj:
                    sb_obj = stockbin.objects.filter(openid=self.request.auth.openid, bin_name=gb['bin_name'], goods_code=detail.goods_code).first()
                    if sb_obj:
                        sb_obj.goods_qty += int(gb['qty'])
                        sb_obj.save()
                    else:
                        stockbin.objects.create(
                            openid=self.request.auth.openid,
                            bin_name=gb['bin_name'],
                            goods_code=detail.goods_code,
                            goods_desc=detail.goods_desc,
                            goods_qty=int(gb['qty']),
                            bin_size=bin_obj.bin_size,
                            bin_property=bin_obj.bin_property,
                            t_code='Return',
                            create_time=timezone.now()
                        )
            
            for db in damage_bins:
                check_bin_capacity(self.request.auth.openid, db['bin_name'], detail.goods_code, int(db['qty']))
                bin_obj = binset.objects.filter(openid=self.request.auth.openid, bin_name=db['bin_name'], is_delete=False).first()
                if bin_obj:
                    sb_obj = stockbin.objects.filter(openid=self.request.auth.openid, bin_name=db['bin_name'], goods_code=detail.goods_code).first()
                    if sb_obj:
                        sb_obj.goods_qty += int(db['qty'])
                        sb_obj.save()
                    else:
                        stockbin.objects.create(
                            openid=self.request.auth.openid,
                            bin_name=db['bin_name'],
                            goods_code=detail.goods_code,
                            goods_desc=detail.goods_desc,
                            goods_qty=int(db['qty']),
                            bin_size=bin_obj.bin_size,
                            bin_property=bin_obj.bin_property,
                            t_code='Return Damage',
                            create_time=timezone.now()
                        )
        
        qs.return_status = 5
        qs.save()
        log_status_change(qs.return_code, 4, 5, self.request)
        return Response({"detail": "Completed"}, status=200)

class ReturnViewPrintViewSet(viewsets.ModelViewSet):
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_fields = ['return_code', 'customer', 'return_status']

    def get_queryset(self):
        id = self.kwargs.get('pk')
        if id:
            return ReturnListModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        return ReturnListModel.objects.filter(openid=self.request.auth.openid, is_delete=False)

    def retrieve(self, request, pk):
        qs = self.get_object()
        context = {}
        detail_list = ReturnDetailModel.objects.filter(openid=self.request.auth.openid, return_code=qs.return_code, is_delete=False)
        context['return_detail'] = serializers.ReturnDetailGetSerializer(detail_list, many=True).data
        
        customer_detail_obj = customer.objects.filter(openid=self.request.auth.openid, customer_name=qs.customer).first()
        context['customer_detail'] = {
            "customer_name": customer_detail_obj.customer_name if customer_detail_obj else qs.customer,
            "customer_city": customer_detail_obj.customer_city if customer_detail_obj else '',
            "customer_address": customer_detail_obj.customer_address if customer_detail_obj else '',
            "customer_contact": customer_detail_obj.customer_contact if customer_detail_obj else ''
        }
        
        warehouse_detail_obj = warehouse.objects.filter(openid=self.request.auth.openid).first()
        context['warehouse_detail'] = {
            "warehouse_name": warehouse_detail_obj.warehouse_name if warehouse_detail_obj else '',
            "warehouse_city": warehouse_detail_obj.warehouse_city if warehouse_detail_obj else '',
            "warehouse_address": warehouse_detail_obj.warehouse_address if warehouse_detail_obj else '',
            "warehouse_contact": warehouse_detail_obj.warehouse_contact if warehouse_detail_obj else ''
        }
        
        context['return_property'] = serializers.ReturnListGetSerializer(qs).data
        context['bar_code'] = qs.bar_code
        return Response(context, status=200)