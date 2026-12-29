from rest_framework import viewsets
from asn.models import AsnDetailModel
from dn.models import DnDetailModel
from asn import serializers as asnserializers
from dn import serializers as dnserializers
from utils.page import MyPageNumberPagination
from utils.datasolve import sumOfList
from utils.fbmsg import FBMsg
from utils.md5 import Md5
from rest_framework.filters import OrderingFilter
from django_filters.rest_framework import DjangoFilterBackend
from rest_framework.response import Response
from asn.filter import AsnDetailFilter
from dn.filter import DnDetailFilter
from rest_framework.exceptions import APIException
from django.shortcuts import render
from dateutil.relativedelta import relativedelta
from django.db.models.functions import TruncMonth, TruncYear, TruncDay, TruncHour, ExtractDay, ExtractMonth
from django.db.models import Count
from django.db import connection
from django.db.models import Q
from django.db.models import Sum
import re
from django.utils import timezone
from staff.models import ListModel as StaffModel
from warehouse.models import WarehouseStaff
from userprofile.models import Users
from django.db.models import Subquery, OuterRef, F, ExpressionWrapper, FloatField, Value
from django.db.models.functions import Coalesce
from goods.models import ListModel as GoodsModel

class ReceiptsViewSet(viewsets.ModelViewSet):
    """
        list:
            Response a data list（all）
    """
    pagination_class = None
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = AsnDetailFilter

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            # Check if user is admin/developer
            is_admin = False
            if self.request.user.is_superuser:
                is_admin = True
            else:
                user_profile = Users.objects.filter(user_id=self.request.user.id).first()
                if user_profile and user_profile.developer:
                    is_admin = True

            qs = AsnDetailModel.objects.none()

            # Filter based on openid
            current_openid = self.request.auth.openid
            staff_obj = StaffModel.objects.filter(openid=current_openid, is_delete=False).first()
            
            # Check if this context is a specific warehouse
            is_warehouse_context = False
            warehouse_obj = None

            # First check if it's a Warehouse OpenID directly
            from warehouse.models import ListModel as WarehouseModel
            warehouse_obj = WarehouseModel.objects.filter(openid=current_openid, is_delete=False).first()
            
            if warehouse_obj:
                is_warehouse_context = True
            elif staff_obj:
                is_warehouse_context = WarehouseStaff.objects.filter(staff=staff_obj, is_delete=False).exists()

            if is_admin and not is_warehouse_context:
                qs = AsnDetailModel.objects.filter(asn_status__gte=4, is_delete=False)
            else:
                warehouse_staff_ids = []
                if warehouse_obj:
                    # Context is a Warehouse -> Get all staff in this warehouse
                    all_wh_staff = WarehouseStaff.objects.filter(warehouse=warehouse_obj, is_delete=False)
                    for ws in all_wh_staff:
                        if ws.staff and ws.staff.openid:
                            warehouse_staff_ids.append(ws.staff.openid)
                elif staff_obj and is_warehouse_context:
                    # Context is a Staff in a Warehouse -> Get all staff in that warehouse
                    wh_staff = WarehouseStaff.objects.filter(staff=staff_obj, is_delete=False).first()
                    if wh_staff:
                        all_wh_staff = WarehouseStaff.objects.filter(warehouse=wh_staff.warehouse, is_delete=False)
                        for ws in all_wh_staff:
                            if ws.staff and ws.staff.openid:
                                warehouse_staff_ids.append(ws.staff.openid)
                
                if warehouse_staff_ids:
                    # Also include the warehouse's own openid in case data is stamped with it
                    qs = AsnDetailModel.objects.filter(Q(openid__in=warehouse_staff_ids) | Q(openid=current_openid), asn_status__gte=4, is_delete=False)
                else:
                    qs = AsnDetailModel.objects.filter(openid=current_openid, asn_status__gte=4, is_delete=False)
            
            # Apply Time Filter
            time_filter = self.request.query_params.get('time_filter', 'day')
            today = timezone.now().date()
            if time_filter == 'week':
                start_date = today - relativedelta(weeks=1)
                qs = qs.filter(create_time__gte=start_date)
            elif time_filter == 'month':
                start_date = today - relativedelta(months=1)
                qs = qs.filter(create_time__gte=start_date)
            elif time_filter == 'year':
                start_date = today - relativedelta(years=1)
                qs = qs.filter(create_time__gte=start_date)
            else:
                # Day - filter for today (00:00 to 23:59)
                qs = qs.filter(create_time__date=today)

            if id is not None:
                qs = qs.filter(id=id)
            
            return qs
        else:
            return AsnDetailModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list']:
            return asnserializers.ASNDetailGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def notice_lang(self):
        lang = self.request.META.get('HTTP_LANGUAGE')
        return lang

    def list(self, request, *args, **kwargs):
        qs = self.get_queryset()
        time_filter = self.request.query_params.get('time_filter', 'day')
        
        dates = []
        cost_series = []
        qty_series = []

        if time_filter == 'day':
            # Group by Hour
            receipt_res = qs.annotate(hour=TruncHour('create_time')) \
                .values('hour').annotate(total_cost=Sum('goods_cost'), total_qty=Sum('goods_qty')).order_by('hour')
            
            # Fill 0-23 hours
            data_map = {item['hour'].hour: item for item in receipt_res}
            for i in range(24):
                dates.append(f"{i:02d}:00")
                if i in data_map:
                    cost_series.append(round(data_map[i]['total_cost'] or 0, 2))
                    qty_series.append(data_map[i]['total_qty'] or 0)
                else:
                    cost_series.append(0)
                    qty_series.append(0)

        elif time_filter == 'year':
            # Group by Month
            receipt_res = qs.annotate(month=TruncMonth('create_time')) \
                .values('month').annotate(total_cost=Sum('goods_cost'), total_qty=Sum('goods_qty')).order_by('month')
            
            for item in receipt_res:
                dates.append(item['month'].strftime("%Y-%m"))
                cost_series.append(round(item['total_cost'] or 0, 2))
                qty_series.append(item['total_qty'] or 0)
                
        else: # week or month
            # Group by Day
            receipt_res = qs.annotate(day=TruncDay('create_time')) \
                .values('day').annotate(total_cost=Sum('goods_cost'), total_qty=Sum('goods_qty')).order_by('day')
            
            for item in receipt_res:
                dates.append(item['day'].strftime("%Y-%m-%d")) # Or %m-%d
                cost_series.append(round(item['total_cost'] or 0, 2))
                qty_series.append(item['total_qty'] or 0)

        context = {
            "dates": dates,
            "cost_series": cost_series,
            "qty_series": qty_series
        }
        return Response(context)

class SalesViewSet(viewsets.ModelViewSet):
    """
        list:
            Response a data list（all）
    """
    pagination_class = None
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
            # Check if user is admin/developer
            is_admin = False
            if self.request.user.is_superuser:
                is_admin = True
            else:
                user_profile = Users.objects.filter(user_id=self.request.user.id).first()
                if user_profile and user_profile.developer:
                    is_admin = True

            qs = DnDetailModel.objects.none()

            # Filter based on openid
            current_openid = self.request.auth.openid
            staff_obj = StaffModel.objects.filter(openid=current_openid, is_delete=False).first()
            
            # Check if this context is a specific warehouse
            is_warehouse_context = False
            warehouse_obj = None

            # First check if it's a Warehouse OpenID directly
            from warehouse.models import ListModel as WarehouseModel
            warehouse_obj = WarehouseModel.objects.filter(openid=current_openid, is_delete=False).first()
            
            if warehouse_obj:
                is_warehouse_context = True
            elif staff_obj:
                is_warehouse_context = WarehouseStaff.objects.filter(staff=staff_obj, is_delete=False).exists()

            if is_admin and not is_warehouse_context:
                qs = DnDetailModel.objects.filter(dn_status__gte=4, is_delete=False)
            else:
                warehouse_staff_ids = []
                if warehouse_obj:
                     # Context is a Warehouse -> Get all staff in this warehouse
                    all_wh_staff = WarehouseStaff.objects.filter(warehouse=warehouse_obj, is_delete=False)
                    for ws in all_wh_staff:
                        if ws.staff and ws.staff.openid:
                            warehouse_staff_ids.append(ws.staff.openid)
                elif staff_obj and is_warehouse_context:
                    # Context is a Staff in a Warehouse -> Get all staff in that warehouse
                    wh_staff = WarehouseStaff.objects.filter(staff=staff_obj, is_delete=False).first()
                    if wh_staff:
                        all_wh_staff = WarehouseStaff.objects.filter(warehouse=wh_staff.warehouse, is_delete=False)
                        for ws in all_wh_staff:
                            if ws.staff and ws.staff.openid:
                                warehouse_staff_ids.append(ws.staff.openid)
                
                if warehouse_staff_ids:
                    # Also include the warehouse's own openid
                    qs = DnDetailModel.objects.filter(Q(openid__in=warehouse_staff_ids) | Q(openid=current_openid), dn_status__gte=4, is_delete=False)
                else:
                    qs = DnDetailModel.objects.filter(openid=current_openid, dn_status__gte=4, is_delete=False)

             # Apply Time Filter
            time_filter = self.request.query_params.get('time_filter', 'day')
            today = timezone.now().date()
            if time_filter == 'week':
                start_date = today - relativedelta(weeks=1)
                qs = qs.filter(create_time__gte=start_date)
            elif time_filter == 'month':
                start_date = today - relativedelta(months=1)
                qs = qs.filter(create_time__gte=start_date)
            elif time_filter == 'year':
                start_date = today - relativedelta(years=1)
                qs = qs.filter(create_time__gte=start_date)
            else:
                # Day - filter for today
                qs = qs.filter(create_time__date=today)

            if id is not None:
                qs = qs.filter(id=id)
            
            return qs
        else:
            return DnDetailModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list']:
            return dnserializers.DNDetailGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def notice_lang(self):
        lang = self.request.META.get('HTTP_LANGUAGE')
        return lang

    def list(self, request, *args, **kwargs):
        qs = self.get_queryset()
        time_filter = self.request.query_params.get('time_filter', 'day')
        
        dates = []
        cost_series = []
        qty_series = []

        if time_filter == 'day':
            # Group by Hour
            receipt_res = qs.annotate(hour=TruncHour('create_time')) \
                .values('hour').annotate(total_cost=Sum('goods_cost'), total_qty=Sum('goods_qty')).order_by('hour')
            
            # Fill 0-23 hours
            data_map = {item['hour'].hour: item for item in receipt_res}
            for i in range(24):
                dates.append(f"{i:02d}:00")
                if i in data_map:
                    cost_series.append(round(data_map[i]['total_cost'] or 0, 2))
                    qty_series.append(data_map[i]['total_qty'] or 0)
                else:
                    cost_series.append(0)
                    qty_series.append(0)

        elif time_filter == 'year':
            # Group by Month
            receipt_res = qs.annotate(month=TruncMonth('create_time')) \
                .values('month').annotate(total_cost=Sum('goods_cost'), total_qty=Sum('goods_qty')).order_by('month')
            
            for item in receipt_res:
                dates.append(item['month'].strftime("%Y-%m"))
                cost_series.append(round(item['total_cost'] or 0, 2))
                qty_series.append(item['total_qty'] or 0)
                
        else: # week or month
            # Group by Day
            receipt_res = qs.annotate(day=TruncDay('create_time')) \
                .values('day').annotate(total_cost=Sum('goods_cost'), total_qty=Sum('goods_qty')).order_by('day')
            
            for item in receipt_res:
                dates.append(item['day'].strftime("%Y-%m-%d")) # Or %m-%d
                cost_series.append(round(item['total_cost'] or 0, 2))
                qty_series.append(item['total_qty'] or 0)

        context = {
            "dates": dates,
            "cost_series": cost_series,
            "qty_series": qty_series
        }
        return Response(context)

class ReturnsViewSet(viewsets.ModelViewSet):
    """
        list:
            Response a data list（all）
    """
    pagination_class = None
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filterset_fields = {
        "return_status": ["exact", "in", "gt", "gte", "lt", "lte"],
        "create_time": ["year", "month", "day", "gt", "gte", "lt", "lte", "range"],
        "update_time": ["year", "month", "day", "gt", "gte", "lt", "lte", "range"]
    } 

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            # Check if user is admin/developer
            is_admin = False
            if self.request.user.is_superuser:
                is_admin = True
            else:
                user_profile = Users.objects.filter(user_id=self.request.user.id).first()
                if user_profile and user_profile.developer:
                    is_admin = True

            from returns.models import ReturnDetailModel
            qs = ReturnDetailModel.objects.none()

            # Filter based on openid
            current_openid = self.request.auth.openid
            staff_obj = StaffModel.objects.filter(openid=current_openid, is_delete=False).first()
            
            # Check if this context is a specific warehouse
            is_warehouse_context = False
            warehouse_obj = None

            # First check if it's a Warehouse OpenID directly
            from warehouse.models import ListModel as WarehouseModel
            warehouse_obj = WarehouseModel.objects.filter(openid=current_openid, is_delete=False).first()
            
            if warehouse_obj:
                is_warehouse_context = True
            elif staff_obj:
                is_warehouse_context = WarehouseStaff.objects.filter(staff=staff_obj, is_delete=False).exists()

            if is_admin and not is_warehouse_context:
                qs = ReturnDetailModel.objects.filter(return_status__gte=5, is_delete=False)
            else:
                warehouse_staff_ids = []
                if warehouse_obj:
                     # Context is a Warehouse -> Get all staff in this warehouse
                    all_wh_staff = WarehouseStaff.objects.filter(warehouse=warehouse_obj, is_delete=False)
                    for ws in all_wh_staff:
                        if ws.staff and ws.staff.openid:
                            warehouse_staff_ids.append(ws.staff.openid)
                elif staff_obj and is_warehouse_context:
                    # Context is a Staff in a Warehouse -> Get all staff in that warehouse
                    wh_staff = WarehouseStaff.objects.filter(staff=staff_obj, is_delete=False).first()
                    if wh_staff:
                        all_wh_staff = WarehouseStaff.objects.filter(warehouse=wh_staff.warehouse, is_delete=False)
                        for ws in all_wh_staff:
                            if ws.staff and ws.staff.openid:
                                warehouse_staff_ids.append(ws.staff.openid)
                
                if warehouse_staff_ids:
                    # Also include the warehouse's own openid
                    qs = ReturnDetailModel.objects.filter(Q(openid__in=warehouse_staff_ids) | Q(openid=current_openid), return_status__gte=5, is_delete=False)
                else:
                    qs = ReturnDetailModel.objects.filter(openid=current_openid, return_status__gte=5, is_delete=False)

             # Apply Time Filter
            time_filter = self.request.query_params.get('time_filter', 'day')
            today = timezone.now().date()
            if time_filter == 'week':
                start_date = today - relativedelta(weeks=1)
                qs = qs.filter(create_time__gte=start_date)
            elif time_filter == 'month':
                start_date = today - relativedelta(months=1)
                qs = qs.filter(create_time__gte=start_date)
            elif time_filter == 'year':
                start_date = today - relativedelta(years=1)
                qs = qs.filter(create_time__gte=start_date)
            else:
                # Day - filter for today
                qs = qs.filter(create_time__date=today)

            if id is not None:
                qs = qs.filter(id=id)
            
            return qs
        else:
            return ReturnDetailModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list']:
             from returns.serializers import ReturnDetailGetSerializer
             return ReturnDetailGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def notice_lang(self):
        lang = self.request.META.get('HTTP_LANGUAGE')
        return lang

    def list(self, request, *args, **kwargs):
        qs = self.get_queryset()

        # Annotate with goods_price from GoodsModel and calculate row_total
        goods_price_subquery = Subquery(
            GoodsModel.objects.filter(
                goods_code=OuterRef('goods_code'),
                openid=OuterRef('openid'),
                is_delete=False
            ).values('goods_price')[:1],
            output_field=FloatField()
        )
        
        qs = qs.annotate(
            fetched_unit_price=Coalesce(goods_price_subquery, 0.0)
        ).annotate(
            row_total=ExpressionWrapper(
                F('fetched_unit_price') * F('goods_actual_qty'),
                output_field=FloatField()
            )
        )

        time_filter = self.request.query_params.get('time_filter', 'day')
        
        dates = []
        cost_series = []
        qty_series = []

        if time_filter == 'day':
            # Group by Hour
            receipt_res = qs.annotate(hour=TruncHour('create_time')) \
                .values('hour').annotate(total_cost=Sum('row_total'), total_qty=Sum('goods_actual_qty')).order_by('hour')
            
            # Fill 0-23 hours
            data_map = {item['hour'].hour: item for item in receipt_res}
            for i in range(24):
                dates.append(f"{i:02d}:00")
                if i in data_map:
                    cost_series.append(round(data_map[i]['total_cost'] or 0, 2))
                    qty_series.append(data_map[i]['total_qty'] or 0)
                else:
                    cost_series.append(0)
                    qty_series.append(0)

        elif time_filter == 'year':
            # Group by Month
            receipt_res = qs.annotate(month=TruncMonth('create_time')) \
                .values('month').annotate(total_cost=Sum('row_total'), total_qty=Sum('goods_actual_qty')).order_by('month')
            
            for item in receipt_res:
                dates.append(item['month'].strftime("%Y-%m"))
                cost_series.append(round(item['total_cost'] or 0, 2))
                qty_series.append(item['total_qty'] or 0)
                
        else: # week or month
            # Group by Day
            receipt_res = qs.annotate(day=TruncDay('create_time')) \
                .values('day').annotate(total_cost=Sum('row_total'), total_qty=Sum('goods_actual_qty')).order_by('day')
            
            for item in receipt_res:
                dates.append(item['day'].strftime("%Y-%m-%d")) # Or %m-%d
                cost_series.append(round(item['total_cost'] or 0, 2))
                qty_series.append(item['total_qty'] or 0)

        context = {
            "dates": dates,
            "cost_series": cost_series,
            "qty_series": qty_series
        }
        return Response(context)
