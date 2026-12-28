from dateutil.relativedelta import relativedelta
from rest_framework import viewsets
from django.conf import settings
from .models import DnListModel, DnDetailModel, PickingListModel
from . import serializers
from .page import MyPageNumberPaginationDNList
from utils.page import MyPageNumberPagination
from utils.datasolve import sumOfList, transportation_calculate
from rest_framework.filters import OrderingFilter
from django_filters.rest_framework import DjangoFilterBackend
from rest_framework.response import Response
from .filter import DnListFilter, DnDetailFilter, DnPickingListFilter
from rest_framework.exceptions import APIException
from customer.models import ListModel as customer
from warehouse.models import ListModel as warehouse, WarehouseStaff
from binset.models import ListModel as binset
from goods.models import ListModel as goods
from payment.models import TransportationFeeListModel as transportation
from stock.models import StockListModel as stocklist
from stock.models import StockBinModel as stockbin
from driver.models import ListModel as driverlist
from driver.models import DispatchListModel as driverdispatch
from scanner.models import ListModel as scanner
from cyclecount.models import QTYRecorder as qtychangerecorder
from cyclecount.models import CyclecountModeDayModel as cyclecount
from django.db.models import Q, Sum
from django.db import transaction
from utils.md5 import Md5
import re
from .serializers import FileListRenderSerializer, FileDetailRenderSerializer
from django.http import StreamingHttpResponse
from django.utils import timezone
from .files import FileListRenderCN, FileListRenderEN, FileDetailRenderCN, FileDetailRenderEN
from rest_framework.settings import api_settings
from staff.models import ListModel as staff
from django.core.files.base import ContentFile
import base64

class DnListViewSet(viewsets.ModelViewSet):
    """
        retrieve:
            Response a data list（get）

        list:
            Response a data list（all）

        create:
            Create a data line（post）

        delete:
            Delete a data line（delete)

    """
    pagination_class = MyPageNumberPaginationDNList
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            empty_qs = DnListModel.objects.filter(
                Q(openid=self.request.auth.openid, dn_status=1, is_delete=False) & Q(customer=''))
            cur_date = timezone.now()
            date_check = relativedelta(day=1)
            if len(empty_qs) > 0:
                for i in range(len(empty_qs)):
                    if empty_qs[i].create_time <= cur_date - date_check:
                        empty_qs[i].delete()
            if id is None:
                return DnListModel.objects.filter(
                    Q(openid=self.request.auth.openid, is_delete=False) & ~Q(customer=''))
            else:
                return DnListModel.objects.filter(
                    Q(openid=self.request.auth.openid, id=id, is_delete=False) & ~Q(customer=''))
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list', 'retrieve', 'destroy']:
            return serializers.DNListGetSerializer
        elif self.action in ['create']:
            return serializers.DNListPostSerializer
        elif self.action in ['update']:
            return serializers.DNListUpdateSerializer
        elif self.action in ['partial_update']:
            return serializers.DNListPartialUpdateSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, *args, **kwargs):
        data = self.request.data
        data['openid'] = self.request.auth.openid
        custom_dn = self.request.GET.get('custom_dn', '')
        if custom_dn:
            data['dn_code'] = custom_dn
        else:
            qs_set = DnListModel.objects.filter(openid=self.request.auth.openid)
            order_day = str(timezone.now().strftime('%Y%m%d'))
            if len(qs_set) > 0:
                dn_last_code = qs_set.order_by('-id').first().dn_code
                if dn_last_code[2:10] == order_day:
                    order_create_no = str(int(dn_last_code[10:]) + 1)
                    data['dn_code'] = 'DN' + order_day + order_create_no
                else:
                    data['dn_code'] = 'DN' + order_day + '1'
            else:
                data['dn_code'] = 'DN' + order_day + '1'
        data['bar_code'] = Md5.md5(str(data['dn_code']))
        serializer = self.get_serializer(data=data)
        serializer.is_valid(raise_exception=True)
        serializer.save()
        scanner.objects.create(openid=self.request.auth.openid, mode="DN", code=data['dn_code'],
                               bar_code=data['bar_code'])
        headers = self.get_success_headers(serializer.data)
        return Response(serializer.data, status=200, headers=headers)

    def destroy(self, request, pk):
        qs = self.get_object()
        if qs.openid != self.request.auth.openid:
            raise APIException({"detail": "Cannot delete data which not yours"})
        else:
            if qs.dn_status == 1:
                qs.is_delete = True
                dn_detail_list = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=qs.dn_code,
                                              dn_status=1, is_delete=False)
                for i in range(len(dn_detail_list)):
                    goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                                goods_code=str(dn_detail_list[i].goods_code)).first()
                    goods_qty_change.dn_stock = goods_qty_change.dn_stock - int(dn_detail_list[i].goods_qty)
                    goods_qty_change.save()
                dn_detail_list.update(is_delete=True)
                qs.save()
                return Response({"detail": "success"}, status=200)
            else:
                raise APIException({"detail": "This order has Confirmed or Deliveried"})

class DnDetailViewSet(viewsets.ModelViewSet):
    """
        retrieve:
            Response a data list（get）

        list:
            Response a data list（all）

        create:
            Create a data line（post）

        update:
            Update a data（put：update）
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
            return serializers.DNDetailGetSerializer
        elif self.action in ['create']:
            return serializers.DNDetailPostSerializer
        elif self.action in ['update']:
            return serializers.DNDetailUpdateSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, *args, **kwargs):
        data = self.request.data
        if DnListModel.objects.filter(openid=self.request.auth.openid, dn_code=str(data['dn_code']), is_delete=False).exists():
            if customer.objects.filter(openid=self.request.auth.openid, customer_name=str(data['customer']), is_delete=False).exists():
                warehouse_id = data.get("warehouse_id")
                if not warehouse_id:
                    check_warehouse = warehouse.objects.filter(openid=self.request.auth.openid).first()
                    if check_warehouse:
                        warehouse_id = check_warehouse.id
                    else:
                        raise APIException({"detail": "Default Warehouse not found"})

                staff_name = ''
                if self.request.user.is_superuser:
                    staff_name = self.request.user.username
                else:
                    staff_obj = staff.objects.filter(openid=self.request.auth.openid,
                                                      id=self.request.META.get('HTTP_OPERATOR')).first()
                    if not staff_obj:
                         staff_obj = staff.objects.filter(openid=self.request.auth.openid, staff_name=self.request.user.username, is_delete=False).first()

                    if staff_obj:
                         staff_name = staff_obj.staff_name
                         # Check for Admin type or Warehouse assignment
                         if staff_obj.staff_type != 'Admin':
                             # Cast warehouse_id to int for safer query
                             try:
                                 w_id = int(warehouse_id)
                             except:
                                 w_id = warehouse_id
                                 
                             if not WarehouseStaff.objects.filter(staff=staff_obj, warehouse_id=w_id, is_delete=False).exists():
                                raise APIException({"detail": f"No access to this warehouse (Staff: {staff_name}, ID: {staff_obj.id}, WarehouseID: {w_id})"})
                    else:
                        raise APIException({"detail": "Operator/Staff does not exist"})
                for i in range(len(data['goods_code'])):
                    search_code = str(data['goods_code'][i])
                    if goods.objects.filter(openid=self.request.auth.openid, goods_code=search_code, is_delete=False).exists() or \
                       goods.objects.filter(openid=self.request.auth.openid, sku=search_code, is_delete=False).exists():
                        check_data = {
                            'openid': self.request.auth.openid,
                            'dn_code': str(data['dn_code']),
                            'customer': str(data['customer']),
                            'goods_code': search_code,
                            'goods_qty': int(data['goods_qty'][i]),
                            'creater': str(staff_name)
                        }
                        # We use a dummy check_data for serializer validation, 
                        # but we've already manually verified the goods existence above.
                        # Note: The serializer might still fail if it strictly validates goods_code,
                        # so we'll pass the goods_code from the found goods_detail later if needed.
                        # For now, let's just ensure the validation loop doesn't block SKUs.
                    else:
                        raise APIException({"detail": str(data['goods_code'][i]) + " does not exists"})
                post_data_list = []
                weight_list = []
                volume_list = []
                cost_list = []
                for j in range(len(data['goods_code'])):
                    search_code = str(data['goods_code'][j])
                    goods_detail = goods.objects.filter(openid=self.request.auth.openid,
                                                        goods_code=search_code,
                                                        is_delete=False).first()
                    if not goods_detail:
                        goods_detail = goods.objects.filter(openid=self.request.auth.openid, sku=search_code, is_delete=False).first()
                    if not goods_detail:
                        raise APIException({"detail": f"Goods {data['goods_code'][j]} not found"})
                    goods_weight = round(goods_detail.goods_weight * int(data['goods_qty'][j]) / 1000, 4)
                    goods_volume = round(goods_detail.unit_volume * int(data['goods_qty'][j]), 4)
                    goods_cost = round(goods_detail.goods_price * int(data['goods_qty'][j]), 2)
                    if stocklist.objects.filter(openid=self.request.auth.openid, goods_code=goods_detail.goods_code,
                                                can_order_stock__gte=0).exists():
                        goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                                    goods_code=goods_detail.goods_code).first()
                        goods_qty_change.dn_stock = goods_qty_change.dn_stock + int(data['goods_qty'][j])
                        goods_qty_change.save()
                    else:
                        stocklist.objects.create(openid=self.request.auth.openid,
                                                 goods_code=goods_detail.goods_code,
                                                 goods_desc=goods_detail.goods_desc,
                                                 dn_stock=int(data['goods_qty'][j]))
                    goods_type_val = data.get('goods_type', [])[j] if data.get('goods_type') and j < len(data.get('goods_type', [])) else ''
                    goods_image_data = data.get('goods_image', [])[j] if data.get('goods_image') and j < len(data.get('goods_image', [])) else None

                    post_data = DnDetailModel(openid=self.request.auth.openid,
                                              dn_code=str(data['dn_code']),
                                              customer=str(data['customer']),
                                              goods_code=goods_detail.goods_code,
                                              goods_desc=str(goods_detail.goods_desc),
                                              goods_qty=int(data['goods_qty'][j]),
                                              goods_weight=goods_weight,
                                              goods_volume=goods_volume,
                                              goods_cost=goods_cost,
                                              goods_type=goods_type_val,
                                              goods_image=goods_image_data,
                                              creater=str(staff_name))
                    weight_list.append(goods_weight)
                    volume_list.append(goods_volume)
                    cost_list.append(goods_cost)
                    post_data_list.append(post_data)
                total_weight = sumOfList(weight_list, len(weight_list))
                total_volume = sumOfList(volume_list, len(volume_list))
                total_cost = sumOfList(cost_list, len(cost_list))
                customer_city = customer.objects.filter(openid=self.request.auth.openid,
                                                        customer_name=str(data['customer']),
                                                        is_delete=False).first().customer_city
                warehouse_city = warehouse.objects.filter(openid=self.request.auth.openid).first().warehouse_city
                transportation_fee = transportation.objects.filter(
                    Q(openid=self.request.auth.openid, send_city__icontains=warehouse_city, receiver_city__icontains=customer_city,
                      is_delete=False) | Q(openid='init_data', send_city__icontains=warehouse_city, receiver_city__icontains=customer_city,
                                           is_delete=False))
                transportation_res = {
                    "detail": []
                }
                if len(transportation_fee) >= 1:
                    transportation_list = []
                    for k in range(len(transportation_fee)):
                        transportation_cost = transportation_calculate(total_weight,
                                                                       total_volume,
                                                                       transportation_fee[k].weight_fee,
                                                                       transportation_fee[k].volume_fee,
                                                                       transportation_fee[k].min_payment)
                        transportation_detail = {
                            "transportation_supplier": transportation_fee[k].transportation_supplier,
                            "transportation_cost": transportation_cost
                        }
                        transportation_list.append(transportation_detail)
                    transportation_res['detail'] = transportation_list
                DnDetailModel.objects.bulk_create(post_data_list, batch_size=100)
                check_data = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=data['dn_code'], is_delete=False)
                for k in range(len(check_data)):
                    res_check_data = check_data.filter(goods_code=check_data[k].goods_code)
                    if res_check_data.count() > 1:
                        combine_qty = []
                        conbine_weight = []
                        conbine_volume = []
                        conbine_cost = []
                        goods_type = ''
                        goods_image = None
                        for z in range(len(res_check_data)):
                            combine_qty.append(res_check_data[z].goods_qty)
                            conbine_weight.append(res_check_data[z].goods_weight)
                            conbine_volume.append(res_check_data[z].goods_volume)
                            conbine_cost.append(res_check_data[z].goods_cost)
                            if res_check_data[z].goods_type:
                                goods_type = res_check_data[z].goods_type
                            if res_check_data[z].goods_image:
                                goods_image = res_check_data[z].goods_image
                            res_check_data[z].delete()
                        DnDetailModel.objects.create(openid=self.request.auth.openid,
                                                     dn_code=str(data['dn_code']),
                                                     customer=str(data['customer']),
                                                     goods_code=str(check_data[k].goods_code),
                                                     goods_desc=str(check_data[k].goods_desc),
                                                     goods_qty=sumOfList(combine_qty, len(combine_qty)),
                                                     goods_weight=sumOfList(conbine_weight, len(conbine_weight)),
                                                     goods_volume=sumOfList(conbine_volume, len(conbine_volume)),
                                                     goods_cost=sumOfList(conbine_cost, len(conbine_cost)),
                                                     goods_type=goods_type,
                                                     goods_image=goods_image,
                                                     creater=str(staff_name))
                DnListModel.objects.filter(openid=self.request.auth.openid, dn_code=str(data['dn_code'])).update(
                    customer=str(data['customer']), total_weight=total_weight, total_volume=total_volume,
                    total_cost=total_cost, transportation_fee=transportation_res)
                return Response({"detail": "success"}, status=200)
            else:
                raise APIException({"detail": "customer does not exists"})
        else:
            raise APIException({"detail": "DN Code does not exists"})

    def update(self, request, *args, **kwargs):
        data = self.request.data
        if DnListModel.objects.filter(openid=self.request.auth.openid, dn_code=str(data['dn_code']),
                                       dn_status=1, is_delete=False).exists():
            if customer.objects.filter(openid=self.request.auth.openid, customer_name=str(data['customer']),
                                       is_delete=False).exists():
                staff_name = staff.objects.filter(openid=self.request.auth.openid,
                                                  id=self.request.META.get('HTTP_OPERATOR')).first().staff_name
                for i in range(len(data['goods_code'])):
                    search_code = str(data['goods_code'][i])
                    if goods.objects.filter(openid=self.request.auth.openid, goods_code=search_code, is_delete=False).exists() or \
                       goods.objects.filter(openid=self.request.auth.openid, sku=search_code, is_delete=False).exists():
                        check_data = {
                            'openid': self.request.auth.openid,
                            'dn_code': str(data['dn_code']),
                            'customer': str(data['customer']),
                            'goods_code': search_code,
                            'goods_qty': int(data['goods_qty'][i]),
                            'creater': str(staff_name)
                        }
                        # Same as create method, ensuring SKUs are not blocked here.
                dn_detail_list = DnDetailModel.objects.filter(openid=self.request.auth.openid,
                                              dn_code=str(data['dn_code']), is_delete=False)
                for v in range(len(dn_detail_list)):
                    goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                                goods_code=str(dn_detail_list[v].goods_code)).first()
                    goods_qty_change.dn_stock = goods_qty_change.dn_stock - dn_detail_list[v].goods_qty
                    if goods_qty_change.dn_stock < 0:
                        goods_qty_change.dn_stock = 0
                    goods_qty_change.save()
                    dn_detail_list[v].is_delete = True
                    dn_detail_list[v].save()
                post_data_list = []
                weight_list = []
                volume_list = []
                cost_list = []
                for j in range(len(data['goods_code'])):
                    search_code = str(data['goods_code'][j])
                    goods_detail = goods.objects.filter(openid=self.request.auth.openid,
                                                        goods_code=search_code,
                                                        is_delete=False).first()
                    if not goods_detail:
                        goods_detail = goods.objects.filter(openid=self.request.auth.openid, sku=search_code, is_delete=False).first()
                    if not goods_detail:
                        raise APIException({"detail": f"Goods {data['goods_code'][j]} not found"})
                    goods_weight = round(goods_detail.goods_weight * int(data['goods_qty'][j]) / 1000, 4)
                    goods_volume = round(goods_detail.unit_volume * int(data['goods_qty'][j]), 4)
                    goods_cost = round(goods_detail.goods_price * int(data['goods_qty'][j]), 2)
                    if stocklist.objects.filter(openid=self.request.auth.openid, goods_code=goods_detail.goods_code,
                                                can_order_stock__gte=0).exists():
                        goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                                    goods_code=goods_detail.goods_code).first()
                        goods_qty_change.dn_stock = goods_qty_change.dn_stock + int(data['goods_qty'][j])
                        goods_qty_change.save()
                    else:
                        stocklist.objects.create(openid=self.request.auth.openid,
                                                 goods_code=goods_detail.goods_code,
                                                 goods_desc=goods_detail.goods_desc,
                                                 dn_stock=int(data['goods_qty'][j]))
                    goods_type_val = data.get('goods_type', [])[j] if data.get('goods_type') and j < len(data.get('goods_type', [])) else ''
                    goods_image_data = data.get('goods_image', [])[j] if data.get('goods_image') and j < len(data.get('goods_image', [])) else None

                    post_data = DnDetailModel(openid=self.request.auth.openid,
                                              dn_code=str(data['dn_code']),
                                              customer=str(data['customer']),
                                              goods_code=goods_detail.goods_code,
                                              goods_desc=str(goods_detail.goods_desc),
                                              goods_qty=int(data['goods_qty'][j]),
                                              goods_weight=goods_weight,
                                              goods_volume=goods_volume,
                                              goods_cost=goods_cost,
                                              goods_type=goods_type_val,
                                              goods_image=goods_image_data,
                                              creater=str(staff_name))
                    weight_list.append(goods_weight)
                    volume_list.append(goods_volume)
                    cost_list.append(goods_cost)
                    post_data_list.append(post_data)
                total_weight = sumOfList(weight_list, len(weight_list))
                total_volume = sumOfList(volume_list, len(volume_list))
                total_cost = sumOfList(cost_list, len(cost_list))
                customer_city = customer.objects.filter(openid=self.request.auth.openid,
                                                        customer_name=str(data['customer']),
                                                        is_delete=False).first().customer_city
                warehouse_city = warehouse.objects.filter(openid=self.request.auth.openid).first().warehouse_city
                transportation_fee = transportation.objects.filter(
                    Q(openid=self.request.auth.openid, send_city__icontains=warehouse_city,
                      receiver_city__icontains=customer_city,
                      is_delete=False) | Q(openid='init_data', send_city__icontains=warehouse_city,
                                           receiver_city__icontains=customer_city,
                                           is_delete=False))
                transportation_res = {
                    "detail": []
                }
                if len(transportation_fee) >= 1:
                    transportation_list = []
                    for k in range(len(transportation_fee)):
                        transportation_cost = transportation_calculate(total_weight,
                                                                       total_volume,
                                                                       transportation_fee[k].weight_fee,
                                                                       transportation_fee[k].volume_fee,
                                                                       transportation_fee[k].min_payment)
                        transportation_detail = {
                            "transportation_supplier": transportation_fee[k].transportation_supplier,
                            "transportation_cost": transportation_cost
                        }
                        transportation_list.append(transportation_detail)
                    transportation_res['detail'] = transportation_list
                DnDetailModel.objects.bulk_create(post_data_list, batch_size=100)
                check_data = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=data['dn_code'], is_delete=False)
                for k in range(len(check_data)):
                    res_check_data = check_data.filter(goods_code=check_data[k].goods_code)
                    if res_check_data.count() > 1:
                        combine_qty = []
                        conbine_weight = []
                        conbine_volume = []
                        conbine_cost = []
                        goods_type = ''
                        goods_image = None
                        for z in range(len(res_check_data)):
                            combine_qty.append(res_check_data[z].goods_qty)
                            conbine_weight.append(res_check_data[z].goods_weight)
                            conbine_volume.append(res_check_data[z].goods_volume)
                            conbine_cost.append(res_check_data[z].goods_cost)
                            if res_check_data[z].goods_type:
                                goods_type = res_check_data[z].goods_type
                            if res_check_data[z].goods_image:
                                goods_image = res_check_data[z].goods_image
                            res_check_data[z].delete()
                        DnDetailModel.objects.create(openid=self.request.auth.openid,
                                                     dn_code=str(data['dn_code']),
                                                     customer=str(data['customer']),
                                                     goods_code=str(check_data[k].goods_code),
                                                     goods_desc=str(check_data[k].goods_desc),
                                                     goods_qty=sumOfList(combine_qty, len(combine_qty)),
                                                     goods_weight=sumOfList(conbine_weight, len(conbine_weight)),
                                                     goods_volume=sumOfList(conbine_volume, len(conbine_volume)),
                                                     goods_cost=sumOfList(conbine_cost, len(conbine_cost)),
                                                     goods_type=goods_type,
                                                     goods_image=goods_image,
                                                     creater=str(staff_name))
                DnListModel.objects.filter(openid=self.request.auth.openid, dn_code=str(data['dn_code'])).update(
                    customer=str(data['customer']), total_weight=total_weight, total_volume=total_volume,
                    total_cost=total_cost, transportation_fee=transportation_res)
                return Response({"detail": "success"}, status=200)
            else:
                raise APIException({"detail": "Customer does not exists"})
        else:
            raise APIException({"detail": "DN Code has been Confirmed or does not exists"})

    def destroy(self, request, pk):
        qs = self.get_object()
        if qs.openid != self.request.auth.openid:
            raise APIException({"detail": "Cannot delete data which not yours"})
        else:
            if qs.dn_status == 2 and qs.back_order_label:
                qs.is_delete = True
                goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                            goods_code=str(qs.goods_code)).first()
                goods_qty_change.back_order_stock = goods_qty_change.back_order_stock - int(qs.goods_qty)
                goods_qty_change.ordered_stock = goods_qty_change.ordered_stock - int(qs.goods_qty)
                goods_qty_change.save()
                qs.save()
                dn_detail_check = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=qs.dn_code, is_delete=False).count()
                if dn_detail_check == 0:
                    dn_list = DnListModel.objects.filter(openid=self.request.auth.openid, dn_code=qs.dn_code, is_delete=False)
                    if dn_list.exists():
                        dn_list.update(is_delete=True)
                return Response({"detail": "success"}, status=200)
            else:
                raise APIException({"detail": "This order has Confirmed or Deliveried"})


class DnViewPrintViewSet(viewsets.ModelViewSet):
    """
        retrieve:
            Response a data list（get）
    """
    serializer_class = serializers.DNListGetSerializer
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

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
                return DnListModel.objects.filter(openid=self.request.auth.openid, is_delete=False)
            else:
                return DnListModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['retrieve']:
            return serializers.DNDetailGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def retrieve(self, request, pk):
        qs = self.get_object()
        if qs.openid != self.request.auth.openid:
            raise APIException({"detail": "Cannot update data which not yours"})
        else:
            context = {}
            dn_detail_list = DnDetailModel.objects.filter(openid=self.request.auth.openid,
                                                          dn_code=qs.dn_code,
                                                          is_delete=False)
            dn_detail = serializers.DNDetailGetSerializer(dn_detail_list, many=True)
            context['dn_detail'] = dn_detail.data
            customer_detail = customer.objects.filter(openid=self.request.auth.openid,
                                                            customer_name=qs.customer).first()
            if customer_detail:
                context['customer_detail'] = {
                    "customer_name": customer_detail.customer_name,
                    "customer_city": customer_detail.customer_city,
                    "customer_address": customer_detail.customer_address,
                    "customer_contact": customer_detail.customer_contact
                }
            else:
                context['customer_detail'] = {}
            
            warehouse_detail = warehouse.objects.filter(openid=self.request.auth.openid).first()
            if warehouse_detail:
                context['warehouse_detail'] = {
                    "warehouse_name": warehouse_detail.warehouse_name,
                    "warehouse_city": warehouse_detail.warehouse_city,
                    "warehouse_address": warehouse_detail.warehouse_address,
                    "warehouse_contact": warehouse_detail.warehouse_contact
                }
            else:
                context['warehouse_detail'] = {}
            
            context['dn_property'] = {
                "dn_code": qs.dn_code,
                "dn_status": qs.dn_status,
                "total_weight": qs.total_weight,
                "total_volume": qs.total_volume,
                "total_cost": qs.total_cost,
                "create_time": qs.create_time.strftime('%Y-%m-%d %H:%M:%S')
            }
        return Response(context, status=200)


class DnNewOrderViewSet(viewsets.ModelViewSet):
    """
        retrieve:
            Response a data list（get）
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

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
                return DnListModel.objects.filter(openid=self.request.auth.openid, is_delete=False)
            else:
                return DnListModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['create']:
            return serializers.DNListPartialUpdateSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, pk):
        qs = self.get_object()
        if qs.openid != self.request.auth.openid:
            raise APIException({"detail": "Cannot delete data which not yours"})
        else:
            if qs.dn_status == 1:
                dn_detail_list = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=qs.dn_code,
                                                              dn_status=1, is_delete=False)
                if dn_detail_list.exists():
                    qs.dn_status = 2
                    for i in range(len(dn_detail_list)):
                        if stocklist.objects.filter(openid=self.request.auth.openid,
                                                    goods_code=str(dn_detail_list[i].goods_code)).exists():
                            pass
                        else:
                            goods_detail = goods.objects.filter(openid=self.request.auth.openid, goods_code=str(dn_detail_list[i].goods_code)).first()
                            stocklist.objects.create(openid=self.request.auth.openid,
                                                     goods_code=str(dn_detail_list[i].goods_code),
                                                     goods_desc=goods_detail.goods_desc,
                                                     supplier=goods_detail.goods_supplier)
                        goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                                    goods_code=str(
                                                                        dn_detail_list[i].goods_code)).first()
                        goods_qty_change.can_order_stock = goods_qty_change.can_order_stock - dn_detail_list[i].goods_qty
                        goods_qty_change.ordered_stock = goods_qty_change.ordered_stock + dn_detail_list[i].goods_qty
                        goods_qty_change.dn_stock = goods_qty_change.dn_stock - dn_detail_list[i].goods_qty
                        if goods_qty_change.can_order_stock < 0:
                            goods_qty_change.can_order_stock = 0
                        goods_qty_change.save()
                    dn_detail_list.update(dn_status=2)
                    qs.save()
                    serializer = self.get_serializer(qs, many=False)
                    headers = self.get_success_headers(serializer.data)
                    return Response(serializer.data, status=200, headers=headers)
                else:
                    raise APIException({"detail": "Please Enter The DN Detail"})
            else:
                raise APIException({"detail": "This DN Status Is Not Pre Order"})

class DnOrderReleaseViewSet(viewsets.ModelViewSet):
    """
        retrieve:
            Response a data list（get）
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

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
                return DnListModel.objects.filter(openid=self.request.auth.openid, dn_status=2, is_delete=False).order_by('create_time')
            else:
                return DnListModel.objects.filter(openid=self.request.auth.openid, dn_status=2, id=id, is_delete=False)
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['create', 'update']:
            return serializers.DNListUpdateSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    @transaction.atomic
    def create(self, request, *args, **kwargs):
        qs = self.get_queryset()
        staff_obj = staff.objects.filter(openid=self.request.auth.openid, id=self.request.META.get('HTTP_OPERATOR')).first()
        staff_name = staff_obj.staff_name if staff_obj else 'Unknown'
        
        for v in range(len(qs)):
            dn_detail_list = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=qs[v].dn_code, dn_status=2, is_delete=False)
            
            # 1. Determine if any backorder is needed for this DN
            any_backorder_needed = False
            for detail in dn_detail_list:
                temp_stock = stocklist.objects.filter(openid=self.request.auth.openid, goods_code=str(detail.goods_code)).first()
                if not temp_stock:
                    any_backorder_needed = True
                    break
                can_pick_now = temp_stock.onhand_stock - temp_stock.inspect_stock - temp_stock.hold_stock - temp_stock.damage_stock - temp_stock.pick_stock
                if detail.goods_qty > can_pick_now:
                    any_backorder_needed = True
                    break

            if any_backorder_needed:
                # Scenario: Partial stock - Split but stay in Status 2
                back_order_list = []
                order_day = str(timezone.now().strftime('%Y%m%d'))
                dn_last_obj = DnListModel.objects.filter(openid=self.request.auth.openid).order_by('-id').first()
                if dn_last_obj and dn_last_obj.dn_code[2:10] == order_day:
                    dn_last_code = re.findall(r'\d+', str(dn_last_obj.dn_code), re.IGNORECASE)
                    back_order_dn_code = 'DN' + str(int(dn_last_code[0]) + 1)
                else:
                    back_order_dn_code = 'DN' + order_day + '1'
                dn_bar_code = Md5.md5(back_order_dn_code)
                
                total_weight = qs[v].total_weight
                total_volume = qs[v].total_volume
                total_cost = qs[v].total_cost

                for i in range(len(dn_detail_list)):
                    goods_detail = goods.objects.filter(openid=self.request.auth.openid, goods_code=str(dn_detail_list[i].goods_code), is_delete=False).first()
                    temp_stock = stocklist.objects.filter(openid=self.request.auth.openid, goods_code=str(dn_detail_list[i].goods_code)).first()
                    
                    can_pick_qty = 0
                    if temp_stock:
                        can_pick_qty = temp_stock.onhand_stock - temp_stock.inspect_stock - temp_stock.hold_stock - temp_stock.damage_stock - temp_stock.pick_stock
                    
                    actual_picked = max(0, min(dn_detail_list[i].goods_qty, can_pick_qty))
                    actual_back = dn_detail_list[i].goods_qty - actual_picked
                    
                    if actual_picked > 0:
                        dn_detail_list[i].goods_qty = actual_picked
                        dn_detail_list[i].goods_weight = round((goods_detail.goods_weight * actual_picked) / 1000, 4) if goods_detail else 0
                        dn_detail_list[i].goods_volume = round(goods_detail.unit_volume * actual_picked, 4) if goods_detail else 0
                        dn_detail_list[i].goods_cost = round(goods_detail.goods_price * actual_picked, 2) if goods_detail else 0
                        dn_detail_list[i].save()
                    else:
                        dn_detail_list[i].is_delete = True
                        dn_detail_list[i].save()

                    if actual_back > 0:
                        bw = round((goods_detail.goods_weight * actual_back) / 1000, 4) if goods_detail else 0
                        bv = round(goods_detail.unit_volume * actual_back, 4) if goods_detail else 0
                        bc = round(goods_detail.goods_price * actual_back, 2) if goods_detail else 0
                        
                        back_order_list.append(DnDetailModel(
                            dn_code=back_order_dn_code, dn_status=2, customer=qs[v].customer,
                            goods_code=dn_detail_list[i].goods_code, goods_desc=dn_detail_list[i].goods_desc,
                            goods_qty=actual_back, goods_weight=bw, goods_volume=bv, goods_cost=bc,
                            goods_type=dn_detail_list[i].goods_type, goods_image=dn_detail_list[i].goods_image,
                            creater=str(staff_name), back_order_label=True, openid=self.request.auth.openid,
                            create_time=dn_detail_list[i].create_time
                        ))
                        total_weight -= bw
                        total_volume -= bv
                        total_cost -= bc
                        if temp_stock and not qs[v].back_order_label:
                            temp_stock.back_order_stock += actual_back
                            temp_stock.save()

                if back_order_list:
                    customer_obj = customer.objects.filter(openid=self.request.auth.openid, customer_name=str(qs[v].customer), is_delete=False).first()
                    c_city = customer_obj.customer_city if customer_obj else ''
                    w_obj = warehouse.objects.filter(openid=self.request.auth.openid).first()
                    w_city = w_obj.warehouse_city if w_obj else ''
                    
                    t_fees = transportation.objects.filter(
                        Q(openid=self.request.auth.openid, send_city__icontains=w_city, receiver_city__icontains=c_city, is_delete=False) |
                        Q(openid='init_data', send_city__icontains=w_city, receiver_city__icontains=c_city, is_delete=False)
                    )
                    
                    new_t_res = {"detail": []}
                    back_t_res = {"detail": []}
                    b_weight = round(sum(d.goods_weight for d in back_order_list), 4)
                    b_volume = round(sum(d.goods_volume for d in back_order_list), 4)
                    b_cost = round(sum(d.goods_cost for d in back_order_list), 2)

                    for tf in t_fees:
                        tc = transportation_calculate(total_weight, total_volume, tf.weight_fee, tf.volume_fee, tf.min_payment)
                        tbc = transportation_calculate(b_weight, b_volume, tf.weight_fee, tf.volume_fee, tf.min_payment)
                        new_t_res['detail'].append({"transportation_supplier": tf.transportation_supplier, "transportation_cost": tc})
                        back_t_res['detail'].append({"transportation_supplier": tf.transportation_supplier, "transportation_cost": tbc})

                    DnListModel.objects.create(
                        openid=self.request.auth.openid, dn_code=back_order_dn_code, dn_status=2,
                        total_weight=b_weight, total_volume=b_volume, total_cost=b_cost,
                        customer=qs[v].customer, creater=str(staff_name), bar_code=dn_bar_code,
                        back_order_label=True, transportation_fee=back_t_res, create_time=qs[v].create_time
                    )
                    scanner.objects.create(openid=self.request.auth.openid, mode="DN", code=back_order_dn_code, bar_code=dn_bar_code)
                    DnDetailModel.objects.bulk_create(back_order_list)

                    qs[v].total_weight = round(total_weight, 4)
                    qs[v].total_volume = round(total_volume, 4)
                    qs[v].total_cost = round(total_cost, 2)
                    qs[v].transportation_fee = new_t_res
                    qs[v].save()

            if any_backorder_needed:
                # Update detail list reference for the remaining items in this DN
                dn_detail_list = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=qs[v].dn_code, dn_status=2, is_delete=False)

            # Proceed with picking logic for the available items in this DN
            picking_list = []
            for detail in dn_detail_list:
                pick_needed = detail.goods_qty
                stock_item = stocklist.objects.filter(openid=self.request.auth.openid, goods_code=str(detail.goods_code)).first()
                bins = stockbin.objects.filter(openid=self.request.auth.openid, goods_code=str(detail.goods_code), bin_property="Normal", goods_qty__gt=0).order_by('id')
                
                dn_pick_qty = 0
                for b in bins:
                    if pick_needed <= 0: break
                    avail = b.goods_qty - b.pick_qty
                    if avail > 0:
                        take = min(pick_needed, avail)
                        b.pick_qty += take
                        b.save()
                        if stock_item:
                            stock_item.ordered_stock -= take
                            stock_item.pick_stock += take
                            if qs[v].back_order_label:
                                stock_item.back_order_stock -= take
                            stock_item.save()
                        picking_list.append(PickingListModel(
                            openid=self.request.auth.openid, dn_code=detail.dn_code, bin_name=b.bin_name,
                            goods_code=b.goods_code, pick_qty=take, creater=str(staff_name), t_code=b.t_code
                        ))
                        dn_pick_qty += take
                        pick_needed -= take
                
                detail.pick_qty = dn_pick_qty
                detail.dn_status = 3
                detail.save()
            
            if picking_list:
                PickingListModel.objects.bulk_create(picking_list)
            
            if dn_detail_list.exists():
                qs[v].dn_status = 3
                qs[v].save()
            else:
                # If everything moved to backorder, this original DN is now empty
                qs[v].is_delete = True
                qs[v].save()
                
        return Response({"detail": "success"}, status=200)

    @transaction.atomic
    def update(self, request, pk):
        qs = self.get_object()
        if qs.openid != self.request.auth.openid:
            raise APIException({"detail": "Cannot Release Order Data Which Not Yours"})
        
        if qs.dn_status != 2:
             raise APIException({"detail": "This Order Does Not in Release Status"})

        staff_obj = staff.objects.filter(openid=self.request.auth.openid, id=self.request.META.get('HTTP_OPERATOR')).first()
        if not staff_obj:
            staff_obj = staff.objects.filter(openid=self.request.auth.openid, staff_name=self.request.user.username, is_delete=False).first()
        if staff_obj:
            staff_name = staff_obj.staff_name
        else:
            raise APIException({"detail": "Operator/Staff does not exist"})

        dn_detail_list = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=qs.dn_code, dn_status=2, is_delete=False)
        
        # 1. Determine if any backorder is needed
        any_backorder_needed = False
        for detail in dn_detail_list:
            temp_stock = stocklist.objects.filter(openid=self.request.auth.openid, goods_code=str(detail.goods_code)).first()
            if not temp_stock:
                any_backorder_needed = True
                break
            can_pick_now = temp_stock.onhand_stock - temp_stock.inspect_stock - temp_stock.hold_stock - temp_stock.damage_stock - temp_stock.pick_stock
            if detail.goods_qty > can_pick_now:
                any_backorder_needed = True
                break

        if any_backorder_needed:
            # Scenario: Partial stock - Split but stay in Status 2
            back_order_list = []
            order_day = str(timezone.now().strftime('%Y%m%d'))
            dn_last_obj = DnListModel.objects.filter(openid=self.request.auth.openid).order_by('-id').first()
            if dn_last_obj and dn_last_obj.dn_code[2:10] == order_day:
                dn_last_code = re.findall(r'\d+', str(dn_last_obj.dn_code), re.IGNORECASE)
                back_order_dn_code = 'DN' + str(int(dn_last_code[0]) + 1)
            else:
                back_order_dn_code = 'DN' + order_day + '1'
            dn_bar_code = Md5.md5(back_order_dn_code)
            
            total_weight = qs.total_weight
            total_volume = qs.total_volume
            total_cost = qs.total_cost

            for i in range(len(dn_detail_list)):
                goods_detail = goods.objects.filter(openid=self.request.auth.openid, goods_code=str(dn_detail_list[i].goods_code), is_delete=False).first()
                temp_stock = stocklist.objects.filter(openid=self.request.auth.openid, goods_code=str(dn_detail_list[i].goods_code)).first()
                
                can_pick_qty = 0
                if temp_stock:
                    can_pick_qty = temp_stock.onhand_stock - temp_stock.inspect_stock - temp_stock.hold_stock - temp_stock.damage_stock - temp_stock.pick_stock
                
                actual_picked = max(0, min(dn_detail_list[i].goods_qty, can_pick_qty))
                actual_back = dn_detail_list[i].goods_qty - actual_picked
                
                if actual_picked > 0:
                    dn_detail_list[i].goods_qty = actual_picked
                    dn_detail_list[i].goods_weight = round((goods_detail.goods_weight * actual_picked) / 1000, 4) if goods_detail else 0
                    dn_detail_list[i].goods_volume = round(goods_detail.unit_volume * actual_picked, 4) if goods_detail else 0
                    dn_detail_list[i].goods_cost = round(goods_detail.goods_price * actual_picked, 2) if goods_detail else 0
                    dn_detail_list[i].save()
                else:
                    dn_detail_list[i].is_delete = True
                    dn_detail_list[i].save()

                if actual_back > 0:
                    bw = round((goods_detail.goods_weight * actual_back) / 1000, 4) if goods_detail else 0
                    bv = round(goods_detail.unit_volume * actual_back, 4) if goods_detail else 0
                    bc = round(goods_detail.goods_price * actual_back, 2) if goods_detail else 0
                    
                    back_order_list.append(DnDetailModel(
                        dn_code=back_order_dn_code, dn_status=2, customer=qs.customer,
                        goods_code=dn_detail_list[i].goods_code, goods_desc=dn_detail_list[i].goods_desc,
                        goods_qty=actual_back, goods_weight=bw, goods_volume=bv, goods_cost=bc,
                        goods_type=dn_detail_list[i].goods_type, goods_image=dn_detail_list[i].goods_image,
                        creater=str(staff_name), back_order_label=True, openid=self.request.auth.openid,
                        create_time=dn_detail_list[i].create_time
                    ))
                    total_weight -= bw
                    total_volume -= bv
                    total_cost -= bc
                    if temp_stock and not qs.back_order_label:
                        temp_stock.back_order_stock += actual_back
                        temp_stock.save()

            if back_order_list:
                customer_obj = customer.objects.filter(openid=self.request.auth.openid, customer_name=str(qs.customer), is_delete=False).first()
                c_city = customer_obj.customer_city if customer_obj else ''
                w_obj = warehouse.objects.filter(openid=self.request.auth.openid).first()
                w_city = w_obj.warehouse_city if w_obj else ''
                
                t_fees = transportation.objects.filter(
                    Q(openid=self.request.auth.openid, send_city__icontains=w_city, receiver_city__icontains=c_city, is_delete=False) |
                    Q(openid='init_data', send_city__icontains=w_city, receiver_city__icontains=c_city, is_delete=False)
                )
                
                new_t_res = {"detail": []}
                back_t_res = {"detail": []}
                b_weight = round(sum(d.goods_weight for d in back_order_list), 4)
                b_volume = round(sum(d.goods_volume for d in back_order_list), 4)
                b_cost = round(sum(d.goods_cost for d in back_order_list), 2)

                for tf in t_fees:
                    tc = transportation_calculate(total_weight, total_volume, tf.weight_fee, tf.volume_fee, tf.min_payment)
                    tbc = transportation_calculate(b_weight, b_volume, tf.weight_fee, tf.volume_fee, tf.min_payment)
                    new_t_res['detail'].append({"transportation_supplier": tf.transportation_supplier, "transportation_cost": tc})
                    back_t_res['detail'].append({"transportation_supplier": tf.transportation_supplier, "transportation_cost": tbc})

                DnListModel.objects.create(
                    openid=self.request.auth.openid, dn_code=back_order_dn_code, dn_status=2,
                    total_weight=b_weight, total_volume=b_volume, total_cost=b_cost,
                    customer=qs.customer, creater=str(staff_name), bar_code=dn_bar_code,
                    back_order_label=True, transportation_fee=back_t_res, create_time=qs.create_time
                )
                scanner.objects.create(openid=self.request.auth.openid, mode="DN", code=back_order_dn_code, bar_code=dn_bar_code)
                DnDetailModel.objects.bulk_create(back_order_list)

                qs.total_weight = round(total_weight, 4)
                qs.total_volume = round(total_volume, 4)
                qs.total_cost = round(total_cost, 2)
                qs.transportation_fee = new_t_res
                qs.save()
        if any_backorder_needed:
            # Update detail list reference for the remaining items in this DN
            dn_detail_list = DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=qs.dn_code, dn_status=2, is_delete=False)

        # Proceed with picking logic for the available items in this DN
        picking_list = []
        for detail in dn_detail_list:
            pick_needed = detail.goods_qty
            stock_item = stocklist.objects.filter(openid=self.request.auth.openid, goods_code=str(detail.goods_code)).first()
            bins = stockbin.objects.filter(openid=self.request.auth.openid, goods_code=str(detail.goods_code), bin_property="Normal", goods_qty__gt=0).order_by('id')
            
            dn_pick_qty = 0
            for b in bins:
                if pick_needed <= 0: break
                avail = b.goods_qty - b.pick_qty
                if avail > 0:
                    take = min(pick_needed, avail)
                    b.pick_qty += take
                    b.save()
                    if stock_item:
                        stock_item.ordered_stock -= take
                        stock_item.pick_stock += take
                        if qs.back_order_label:
                            stock_item.back_order_stock -= take
                        stock_item.save()
                    picking_list.append(PickingListModel(
                        openid=self.request.auth.openid, dn_code=detail.dn_code, bin_name=b.bin_name,
                        goods_code=b.goods_code, pick_qty=take, creater=str(staff_name), t_code=b.t_code
                    ))
                    dn_pick_qty += take
                    pick_needed -= take
            
            detail.pick_qty = dn_pick_qty
            detail.dn_status = 3
            detail.save()
        
        if picking_list:
            PickingListModel.objects.bulk_create(picking_list)
        
        if dn_detail_list.exists():
            qs.dn_status = 3
            qs.save()
            return Response({"detail": "Order released to picking. Any missing inventory has been moved to backorder."}, status=200)
        else:
            # If everything moved to backorder, this original DN is now empty
            qs.is_delete = True
            qs.save()
            return Response({"detail": "Order moved completely to backorder due to zero inventory."}, status=200)

class DnPickingListViewSet(viewsets.ModelViewSet):
    """
        retrieve:
            Picklist for pk
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            return DnListModel.objects.filter(openid=self.request.auth.openid, id=id)
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['retrieve']:
            return serializers.DNListGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def retrieve(self, request, pk):
        qs = self.get_object()
        if qs.dn_status < 3:
            raise APIException({"detail": "No Picking List Been Created"})
        else:
            picking_qs = PickingListModel.objects.filter(openid=self.request.auth.openid, dn_code=qs.dn_code)
            serializer = serializers.DNPickingListGetSerializer(picking_qs, many=True)
            return Response(serializer.data, status=200)

class DnPickingListFilterViewSet(viewsets.ModelViewSet):
    """
        list:
            Picklist for Filter
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnPickingListFilter

    def get_queryset(self):
        if self.request.user:
            return PickingListModel.objects.filter(openid=self.request.auth.openid)
        else:
            return PickingListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list']:
            return serializers.DNPickingCheckGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

class DnPickedViewSet(viewsets.ModelViewSet):
    """
        create:
            Finish Picked
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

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
                return DnListModel.objects.filter(openid=self.request.auth.openid, is_delete=False)
            else:
                return DnListModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['create', 'update']:
            return serializers.DNListUpdateSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, pk):
        delete_data = stockbin.objects.filter(openid=self.request.auth.openid,
                                                   goods_qty=0,
                                                   pick_qty=0,
                                                   picked_qty=0)
        if delete_data.exists():
            for i in delete_data:
                i.delete()
        qs = self.get_object()
        if qs.dn_status != 3:
            raise APIException({"detail": "This dn Status Not Pre Pick"})
        else:
            data = self.request.data
            for i in range(len(data['goodsData'])):
                pick_qty_change = PickingListModel.objects.filter(openid=self.request.auth.openid,
                                                                  dn_code=str(data['dn_code']),
                                                                  picking_status=0,
                                                                  t_code=str(data['goodsData'][i].get('t_code'))).first()
                if int(data['goodsData'][i].get('picked_qty')) < 0:
                    raise APIException({"detail": str(data['goodsData'][i].get('goods_code')) + " Picked Qty Must >= 0"})
                else:
                    if int(data['goodsData'][i].get('picked_qty')) > pick_qty_change.pick_qty:
                        raise APIException({"detail": str(data['goodsData'][i].get('goods_code')) + " Picked Qty Must Less Than Pick Qty"})
                    else:
                        continue
            qs.dn_status = 4
            staff_obj = staff.objects.filter(openid=self.request.auth.openid, id=self.request.META.get('HTTP_OPERATOR')).first()
            staff_name = staff_obj.staff_name if staff_obj else 'Unknown'
            for j in range(len(data['goodsData'])):
                goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                            goods_code=str(data['goodsData'][j].get('goods_code'))).first()
                dn_detail = DnDetailModel.objects.filter(openid=self.request.auth.openid,
                                                         dn_code=str(data['dn_code']),
                                                         customer=str(data['customer']),
                                                         goods_code=str(data['goodsData'][j].get('goods_code'))).first()
                bin_qty_change = stockbin.objects.filter(openid=self.request.auth.openid,
                                                         t_code=str(data['goodsData'][j].get('t_code'))).first()
                pick_qty_change = PickingListModel.objects.filter(openid=self.request.auth.openid,
                                                                  dn_code=str(data['dn_code']),
                                                                  picking_status=0,
                                                                  t_code=str(data['goodsData'][j].get('t_code'))).first()
                qtychangerecorder.objects.create(openid=self.request.auth.openid,
                                                 mode_code=dn_detail.dn_code,
                                                 bin_name=bin_qty_change.bin_name,
                                                 goods_code=bin_qty_change.goods_code,
                                                 goods_desc=bin_qty_change.goods_desc,
                                                 goods_qty=0 - int(data['goodsData'][j].get('pick_qty')),
                                                 store_code=bin_qty_change.t_code,
                                                 creater=str(staff_name)
                                                 )
                cur_date = timezone.now().date()
                bin_stock = stockbin.objects.filter(openid=self.request.auth.openid,
                                                    bin_name=bin_qty_change.bin_name,
                                                    goods_code=bin_qty_change.goods_code,
                                                    ).aggregate(sum=Sum('goods_qty'))["sum"]
                cycle_qty = bin_stock - int(data['goodsData'][j].get('pick_qty'))
                cyclecount.objects.filter(openid=self.request.auth.openid,
                                          bin_name=bin_qty_change.bin_name,
                                          goods_code=bin_qty_change.goods_code,
                                          create_time__gte=cur_date).update(goods_qty=cycle_qty)
                if int(data['goodsData'][j].get('picked_qty')) == pick_qty_change.pick_qty:
                    goods_qty_change.onhand_stock = goods_qty_change.onhand_stock - int(data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.pick_stock = goods_qty_change.pick_stock - int(data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.picked_stock = goods_qty_change.picked_stock + int(data['goodsData'][j].get('picked_qty'))
                    pick_qty_change.picked_qty = int(data['goodsData'][j].get('picked_qty'))
                    pick_qty_change.picking_status = 1
                    bin_qty_change.goods_qty = bin_qty_change.goods_qty - int(data['goodsData'][j].get('picked_qty'))
                    bin_qty_change.pick_qty = bin_qty_change.pick_qty - int(data['goodsData'][j].get('picked_qty'))
                    bin_qty_change.picked_qty = bin_qty_change.picked_qty + int(data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.save()
                    pick_qty_change.save()
                    bin_qty_change.save()
                elif int(data['goodsData'][j].get('picked_qty')) < pick_qty_change.pick_qty:
                    goods_qty_change.onhand_stock = goods_qty_change.onhand_stock - int(data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.pick_stock = goods_qty_change.pick_stock - dn_detail.pick_qty
                    goods_qty_change.picked_stock = goods_qty_change.picked_stock + int(data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.can_order_stock = goods_qty_change.can_order_stock + (int(pick_qty_change.pick_qty) - int(
                        data['goodsData'][j].get('picked_qty')))
                    pick_qty_change.picked_qty = int(data['goodsData'][j].get('picked_qty'))
                    pick_qty_change.picking_status = 1
                    bin_qty_change.goods_qty = bin_qty_change.goods_qty - int(data['goodsData'][j].get('picked_qty'))
                    bin_qty_change.pick_qty = bin_qty_change.pick_qty - pick_qty_change.pick_qty
                    bin_qty_change.picked_qty = bin_qty_change.picked_qty + int(data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.save()
                    pick_qty_change.save()
                    bin_qty_change.save()
                dn_detail.picked_qty = dn_detail.picked_qty + int(data['goodsData'][j].get('pick_qty'))
                if dn_detail.dn_status == 3:
                    dn_detail.dn_status = 4
                if dn_detail.pick_qty > 0:
                    dn_detail.pick_qty = 0
                dn_detail.save()
            if DnDetailModel.objects.filter(openid=self.request.auth.openid, dn_code=str(data['dn_code']), dn_status=3).exists() is False:
                qs.save()
            return Response({"Detail": "success"}, status=200)

    def update(self, request, *args, **kwargs):
        delete_data = stockbin.objects.filter(openid=self.request.auth.openid,
                                              goods_qty=0,
                                              pick_qty=0,
                                              picked_qty=0)
        if delete_data.exists():
            for i in delete_data:
                i.delete()
        data = self.request.data
        qs = self.get_queryset().filter(dn_code=data['dn_code']).first()
        if qs.dn_status != 3:
            raise APIException({"detail": "This dn Status Not Pre Pick"})
        else:
            for i in range(len(data['goodsData'])):
                pick_qty_change = PickingListModel.objects.filter(openid=self.request.auth.openid,
                                                                  dn_code=str(data['dn_code']),
                                                                  picking_status=0,
                                                                  t_code=str(
                                                                      data['goodsData'][i].get('t_code'))).first()
                if int(data['goodsData'][i].get('picked_qty')) < 0:
                    raise APIException(
                        {"detail": str(data['goodsData'][i].get('goods_code')) + " Picked Qty Must >= 0"})
                else:
                    if int(data['goodsData'][i].get('picked_qty')) > pick_qty_change.pick_qty:
                        raise APIException(
                            {"detail": str(
                                data['goodsData'][i].get('goods_code')) + " Picked Qty Must Less Than Pick Qty"})
                    else:
                        continue
            qs.dn_status = 4
            staff_name = staff.objects.filter(openid=self.request.auth.openid,
                                              id=self.request.META.get('HTTP_OPERATOR')).first().staff_name
            for j in range(len(data['goodsData'])):
                goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                            goods_code=str(
                                                                data['goodsData'][j].get('goods_code'))).first()
                dn_detail = DnDetailModel.objects.filter(openid=self.request.auth.openid,
                                                         dn_code=str(data['dn_code']),
                                                         customer=str(data['customer']),
                                                         goods_code=str(data['goodsData'][j].get('goods_code'))).first()
                bin_qty_change = stockbin.objects.filter(openid=self.request.auth.openid,
                                                         t_code=str(data['goodsData'][j].get('t_code'))).first()
                pick_qty_change = PickingListModel.objects.filter(openid=self.request.auth.openid,
                                                                  dn_code=str(data['dn_code']),
                                                                  picking_status=0,
                                                                  t_code=str(
                                                                      data['goodsData'][j].get('t_code'))).first()
                qtychangerecorder.objects.create(openid=self.request.auth.openid,
                                                 mode_code=dn_detail.dn_code,
                                                 bin_name=bin_qty_change.bin_name,
                                                 goods_code=bin_qty_change.goods_code,
                                                 goods_desc=bin_qty_change.goods_desc,
                                                 goods_qty=0 - int(data['goodsData'][j].get('picked_qty')),
                                                 store_code=bin_qty_change.t_code,
                                                 creater=str(staff_name)
                                                 )
                cur_date = timezone.now().date()
                bin_stock = stockbin.objects.filter(openid=self.request.auth.openid,
                                                    bin_name=bin_qty_change.bin_name,
                                                    goods_code=bin_qty_change.goods_code,
                                                    ).aggregate(sum=Sum('goods_qty'))["sum"]
                cycle_qty = bin_stock - int(data['goodsData'][j].get('picked_qty'))
                cyclecount.objects.filter(openid=self.request.auth.openid,
                                          bin_name=bin_qty_change.bin_name,
                                          goods_code=bin_qty_change.goods_code,
                                          create_time__gte=cur_date).update(goods_qty=cycle_qty)
                if int(data['goodsData'][j].get('picked_qty')) == pick_qty_change.pick_qty:
                    goods_qty_change.onhand_stock = goods_qty_change.onhand_stock - int(
                        data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.pick_stock = goods_qty_change.pick_stock - int(
                        data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.picked_stock = goods_qty_change.picked_stock + int(
                        data['goodsData'][j].get('picked_qty'))
                    pick_qty_change.picked_qty = int(data['goodsData'][j].get('picked_qty'))
                    pick_qty_change.picking_status = 1
                    bin_qty_change.goods_qty = bin_qty_change.goods_qty - int(data['goodsData'][j].get('picked_qty'))
                    bin_qty_change.pick_qty = bin_qty_change.pick_qty - int(data['goodsData'][j].get('picked_qty'))
                    bin_qty_change.picked_qty = bin_qty_change.picked_qty + int(data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.save()
                    pick_qty_change.save()
                    bin_qty_change.save()
                elif int(data['goodsData'][j].get('picked_qty')) < pick_qty_change.pick_qty:
                    goods_qty_change.onhand_stock = goods_qty_change.onhand_stock - int(
                        data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.pick_stock = goods_qty_change.pick_stock - dn_detail.pick_qty
                    goods_qty_change.picked_stock = goods_qty_change.picked_stock + int(
                        data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.can_order_stock = goods_qty_change.can_order_stock + (
                                int(pick_qty_change.pick_qty) - int(
                            data['goodsData'][j].get('picked_qty')))
                    pick_qty_change.picked_qty = int(data['goodsData'][j].get('picked_qty'))
                    pick_qty_change.picking_status = 1
                    bin_qty_change.goods_qty = bin_qty_change.goods_qty - pick_qty_change.pick_qty
                    bin_qty_change.pick_qty = bin_qty_change.pick_qty - pick_qty_change.pick_qty
                    bin_qty_change.picked_qty = bin_qty_change.picked_qty + int(data['goodsData'][j].get('picked_qty'))
                    goods_qty_change.save()
                    pick_qty_change.save()
                    bin_qty_change.save()
                dn_detail.picked_qty = dn_detail.picked_qty + int(data['goodsData'][j].get('picked_qty'))
                if dn_detail.pick_qty > 0:
                    dn_detail.pick_qty = 0
                if PickingListModel.objects.filter(openid=self.request.auth.openid, dn_code=str(data['dn_code']), picking_status=0).exists():
                    dn_detail.save()
                else:
                    qs.save()
                    dn_detail.dn_status = 4
                    dn_detail.save()
            return Response({"Detail": "success"}, status=200)

class DnDispatchViewSet(viewsets.ModelViewSet):
    """
        create:
            Confirm Dispatch
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            return DnListModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['create']:
            return serializers.DNListUpdateSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, pk):
        qs = self.get_object()
        if qs.dn_status != 4:
            raise APIException({"detail": "This DN Status Not Picked"})
        else:
            qs.dn_status = 5
            data = self.request.data
            staff_obj = staff.objects.filter(openid=self.request.auth.openid, id=self.request.META.get('HTTP_OPERATOR')).first()
            staff_name = staff_obj.staff_name if staff_obj else 'Unknown'
            if driverlist.objects.filter(openid=self.request.auth.openid,
                                         driver_name=str(data['driver']),
                                         is_delete=False).exists():
                driver = driverlist.objects.filter(openid=self.request.auth.openid,
                                                   driver_name=str(data['driver']),
                                                   is_delete=False).first()
                dn_detail = DnDetailModel.objects.filter(openid=self.request.auth.openid,
                                                         dn_code=str(data['dn_code']),
                                                         dn_status=4, customer=qs.customer,
                                                         )
                pick_qty_change = PickingListModel.objects.filter(openid=self.request.auth.openid,
                                                                  dn_code=str(data['dn_code']))
                for i in range(len(dn_detail)):
                    goods_qty_change = stocklist.objects.filter(openid=self.request.auth.openid,
                                                                goods_code=dn_detail[i].goods_code).first()
                    goods_qty_change.goods_qty = goods_qty_change.goods_qty - dn_detail[i].picked_qty
                    goods_qty_change.picked_stock = goods_qty_change.picked_stock - dn_detail[i].picked_qty
                    dn_detail[i].dn_status = 5
                    dn_detail[i].intransit_qty = dn_detail[i].picked_qty
                    dn_detail[i].save()
                    goods_qty_change.save()
                    if goods_qty_change.goods_qty == 0 and goods_qty_change.back_order_stock == 0:
                        goods_qty_change.delete()
                for j in range(len(pick_qty_change)):
                    bin_qty_change = stockbin.objects.filter(openid=self.request.auth.openid,
                                                             goods_code=pick_qty_change[j].goods_code,
                                                             bin_name=pick_qty_change[j].bin_name,
                                                             t_code=pick_qty_change[j].t_code).first()
                    bin_qty_change.picked_qty = bin_qty_change.picked_qty - pick_qty_change[j].picked_qty
                    bin_qty_change.save()
                    bin_stock_check = stockbin.objects.filter(openid=self.request.auth.openid,
                                                              goods_code=pick_qty_change[j].goods_code,
                                                              bin_name=pick_qty_change[j].bin_name,
                                                              t_code=pick_qty_change[j].t_code).first()
                    if bin_stock_check.goods_qty == 0 and bin_stock_check.pick_qty == 0 and bin_stock_check.picked_qty == 0:
                        bin_stock_check.delete()
                        if stockbin.objects.filter(openid=self.request.auth.openid,
                                                   bin_name=bin_stock_check.bin_name,
                                                   goods_qty__gt=0).exists() is False:
                            binset.objects.filter(openid=self.request.auth.openid,
                                                  bin_name=pick_qty_change[j].bin_name).update(empty_label=True)
                driverdispatch.objects.create(openid=self.request.auth.openid,
                                              driver_name=driver.driver_name,
                                              dn_code=str(data['dn_code']),
                                              contact=driver.contact,
                                              creater=str(staff_name))
                qs.save()
                return Response({"detail": "success"}, status=200)
            else:
                raise APIException({"detail": "Driver Does Not Exists"})

class DnPODViewSet(viewsets.ModelViewSet):
    """
        create:
            Confirm Dispatch
    """
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            return DnListModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['create']:
            return serializers.DNListUpdateSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, pk):
        qs = self.get_object()
        if qs.dn_status != 5:
            raise APIException({"detail": "This DN Status Not Intran-Sit"})
        else:
            qs.dn_status = 6
            data = self.request.data
            for i in range(len(data['goodsData'])):
                delivery_damage_qty = data['goodsData'][i].get('delivery_damage_qty')
                delivery_actual_qty = data['goodsData'][i].get('intransit_qty')
                if delivery_actual_qty < 0:
                    raise APIException({"detail": "Delivery Actual QTY Must >= 0"})
                else:
                    if delivery_damage_qty < 0:
                        raise APIException({"detail": "Delivery Damage QTY Must >= 0"})
            dn_detail = DnDetailModel.objects.filter(openid=self.request.auth.openid,
                                                     dn_code=str(data['dn_code']),
                                                     dn_status=5, customer=qs.customer,
                                                     )
            for j in range(len(data['goodsData'])):
                delivery_damage_qty = data['goodsData'][j].get('delivery_damage_qty')
                delivery_actual_qty = data['goodsData'][j].get('intransit_qty')
                goods_code = data['goodsData'][j].get('goods_code')
                if delivery_damage_qty > 0:
                    goods_detail = dn_detail.filter(goods_code=goods_code).first()
                    if delivery_actual_qty > goods_detail.intransit_qty:
                        goods_detail.delivery_actual_qty = delivery_actual_qty
                        goods_detail.delivery_more_qty = delivery_actual_qty - goods_detail.intransit_qty
                        goods_detail.delivery_damage_qty = delivery_damage_qty
                        goods_detail.intransit_qty = 0
                        goods_detail.dn_status = 6
                    elif delivery_actual_qty < goods_detail.intransit_qty:
                        goods_detail.delivery_actual_qty = delivery_actual_qty
                        goods_detail.delivery_shortage_qty = goods_detail.intransit_qty - delivery_actual_qty
                        goods_detail.delivery_damage_qty = delivery_damage_qty
                        goods_detail.intransit_qty = 0
                        goods_detail.dn_status = 6
                    elif delivery_actual_qty == goods_detail.intransit_qty:
                        goods_detail.delivery_actual_qty = delivery_actual_qty
                        goods_detail.delivery_damage_qty = delivery_damage_qty
                        goods_detail.intransit_qty = 0
                        goods_detail.dn_status = 6
                    else:
                        continue
                    goods_detail.save()
                elif delivery_damage_qty == 0:
                    goods_detail = dn_detail.filter(goods_code=goods_code).first()
                    if delivery_actual_qty > goods_detail.intransit_qty:
                        goods_detail.delivery_actual_qty = delivery_actual_qty
                        goods_detail.delivery_more_qty = delivery_actual_qty - goods_detail.intransit_qty
                        goods_detail.intransit_qty = 0
                        goods_detail.dn_status = 6
                    elif delivery_actual_qty < goods_detail.intransit_qty:
                        goods_detail.delivery_actual_qty = delivery_actual_qty
                        goods_detail.delivery_shortage_qty = goods_detail.intransit_qty - delivery_actual_qty
                        goods_detail.intransit_qty = 0
                        goods_detail.dn_status = 6
                    elif delivery_actual_qty == goods_detail.intransit_qty:
                        goods_detail.delivery_actual_qty = delivery_actual_qty
                        goods_detail.intransit_qty = 0
                        goods_detail.dn_status = 6
                    else:
                        continue
                    goods_detail.save()
            qs.save()
            return Response({"detail": "success"}, status=200)

class FileListDownloadView(viewsets.ModelViewSet):
    renderer_classes = (FileListRenderCN, ) + tuple(api_settings.DEFAULT_RENDERER_CLASSES)
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['id', "create_time", "update_time", ]
    filter_class = DnListFilter

    def get_project(self):
        try:
            id = self.kwargs.get('pk')
            return id
        except:
            return None

    def get_queryset(self):
        id = self.get_project()
        if self.request.user:
            empty_qs = DnListModel.objects.filter(
                Q(openid=self.request.auth.openid, dn_status=1, is_delete=False) & Q(customer=''))
            cur_date = timezone.now()
            date_check = relativedelta(day=1)
            if len(empty_qs) > 0:
                for i in range(len(empty_qs)):
                    if empty_qs[i].create_time <= cur_date - date_check:
                        empty_qs[i].delete()
            if id is None:
                return DnListModel.objects.filter(
                    Q(openid=self.request.auth.openid, is_delete=False) & ~Q(customer=''))
            else:
                return DnListModel.objects.filter(
                    Q(openid=self.request.auth.openid, id=id, is_delete=False) & ~Q(customer=''))
        else:
            return DnListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list']:
            return serializers.FileListRenderSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def get_lang(self, data):
        lang = self.request.META.get('HTTP_LANGUAGE')
        if lang:
            if lang == 'zh-hans':
                return FileListRenderCN().render(data)
            else:
                return FileListRenderEN().render(data)
        else:
            return FileListRenderEN().render(data)

    def list(self, request, *args, **kwargs):
        from datetime import datetime
        dt = datetime.now()
        data = (
            FileListRenderSerializer(instance).data
            for instance in self.filter_queryset(self.get_queryset())
        )
        renderer = self.get_lang(data)
        response = StreamingHttpResponse(
            renderer,
            content_type="text/csv"
        )
        response['Content-Disposition'] = "attachment; filename='dnlist_{}.csv'".format(str(dt.strftime('%Y%m%d%H%M%S%f')))
        return response

class FileDetailDownloadView(viewsets.ModelViewSet):
    renderer_classes = (FileDetailRenderCN, ) + tuple(api_settings.DEFAULT_RENDERER_CLASSES)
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
        if self.action in ['list']:
            return serializers.FileDetailRenderSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def get_lang(self, data):
        lang = self.request.META.get('HTTP_LANGUAGE')
        if lang:
            if lang == 'zh-hans':
                return FileDetailRenderCN().render(data)
            else:
                return FileDetailRenderEN().render(data)
        else:
            return FileDetailRenderEN().render(data)

    def list(self, request, *args, **kwargs):
        from datetime import datetime
        dt = datetime.now()
        data = (
            FileDetailRenderSerializer(instance).data
            for instance in self.filter_queryset(self.get_queryset())
        )
        renderer = self.get_lang(data)
        response = StreamingHttpResponse(
            renderer,
            content_type="text/csv"
        )
        response['Content-Disposition'] = "attachment; filename='dndetail_{}.csv'".format(str(dt.strftime('%Y%m%d%H%M%S%f')))
        return response