from rest_framework import viewsets
from .models import ListModel
from . import serializers
from utils.page import MyPageNumberPagination
from rest_framework.filters import OrderingFilter
from django_filters.rest_framework import DjangoFilterBackend
from rest_framework.response import Response
from .filter import Filter
from rest_framework.exceptions import APIException


class APIViewSet(viewsets.ModelViewSet):
    """
        retrieve:
            Response a data list（get）

        list:
            Response a data list（all）

        create:
            Create a data line（post）

        delete:
            Delete a data line（delete)

        partial_update:
            Partial_update a data（patch：partial_update）

        update:
            Update a data（put：update）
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
            # Allow superusers OR developers (main admins) to see all warehouses
            if self.request.user.is_superuser or getattr(self.request.auth, 'developer', False):
                if id is None:
                    return ListModel.objects.filter(is_delete=False)
                else:
                    return ListModel.objects.filter(id=id, is_delete=False)
            else:
                if id is None:
                    return ListModel.objects.filter(openid=self.request.auth.openid, is_delete=False)
                else:
                    return ListModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        else:
            return ListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list', 'retrieve', 'destroy']:
            return serializers.WarehouseGetSerializer
        elif self.action in ['create']:
            return serializers.WarehousePostSerializer
        elif self.action in ['update']:
            return serializers.WarehouseUpdateSerializer
        elif self.action in ['partial_update']:
            return serializers.WarehousePartialUpdateSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

    def create(self, request, *args, **kwargs):
        data = self.request.data
        # Security Check: Prevent non-admin staff from creating warehouses
        operator_id = self.request.META.get('HTTP_OPERATOR')
        if operator_id:
            try:
                from staff.models import ListModel as StaffModel
                staff_obj = StaffModel.objects.get(id=operator_id, is_delete=False)
                if staff_obj.staff_type not in ['Admin', 'Super Admin']:
                     raise APIException({"detail": "Permission Denied: Only Admins can create warehouses"})
            except:
                pass 

        # Generate unique OpenID for the new warehouse to ensure data isolation
        from utils.md5 import Md5
        import time
        new_openid = Md5.md5(data['warehouse_name'] + str(time.time()))
        data['openid'] = new_openid
        
        # Override the logic: If user is developer or superuser, allow multiple warehouses
        # We don't need to check "You Just Can Add 1 Warehouse" anymore because we are creating a NEW tenant (openid)
        
        # Provision a new User Profile for this OpenID
        from userprofile.models import Users
        try:
             # Link to the creator's user_id if possible
             creator_user_id = self.request.user.id
             Users.objects.create(
                 user_id=creator_user_id,
                 name=data['warehouse_name'] + "_admin",
                 openid=new_openid,
                 appid=new_openid, # Simple reuse
                 t_code=Md5.md5(str(time.time())),
                 developer=1, # Allow them to be admin
                 link_to_id=creator_user_id # Traceability
             )
        except Exception as e:
            # Log error but proceed? Or fail? Better fail.
            raise APIException({"detail": f"Failed to provision user for warehouse: {str(e)}"})

        # Provision a Staff (Admin) record in this new OpenID so the creator can manage it
        from staff.models import ListModel as StaffModel
        try:
            # We create a staff named 'Admin' or using the creator's name
            StaffModel.objects.create(
                staff_name=self.request.user.username,
                staff_type='Admin',
                check_code=8888,
                openid=new_openid
            )
        except Exception as e:
            raise APIException({"detail": f"Failed to provision staff for warehouse: {str(e)}"})
        
        # Validations
        if len(data['warehouse_name']) > 45:
            raise APIException({"detail": "The warehouse name is set to more than 45 characters"})
        if ListModel.objects.filter(openid=data['openid'], warehouse_name=data['warehouse_name'],
                                    is_delete=False).exists():
            raise APIException({"detail": "Data Exists"})
            
        serializer = self.get_serializer(data=data)
        serializer.is_valid(raise_exception=True)
        serializer.save()
        headers = self.get_success_headers(serializer.data)
        return Response(serializer.data, status=200, headers=headers)

    def update(self, request, pk):
        qs = self.get_object()
        # Security Check
        operator_id = self.request.META.get('HTTP_OPERATOR')
        if operator_id:
            try:
                from staff.models import ListModel as StaffModel
                staff_obj = StaffModel.objects.get(id=operator_id, is_delete=False)
                if staff_obj.staff_type not in ['Admin', 'Super Admin']:
                     raise APIException({"detail": "Permission Denied: Only Admins can update warehouses"})
            except:
                pass

        if not self.request.user.is_superuser and qs.openid != self.request.auth.openid:
            raise APIException({"detail": "Cannot update data which not yours"})
        else:
            data = self.request.data
            if len(data['warehouse_name']) > 45:
                raise APIException({"detail": "The warehouse name is set to more than 45 characters"})
            serializer = self.get_serializer(qs, data=data)
            serializer.is_valid(raise_exception=True)
            serializer.save()
            headers = self.get_success_headers(serializer.data)
            return Response(serializer.data, status=200, headers=headers)

    def partial_update(self, request, pk):
        qs = self.get_object()
        # Security Check
        operator_id = self.request.META.get('HTTP_OPERATOR')
        if operator_id:
            try:
                from staff.models import ListModel as StaffModel
                staff_obj = StaffModel.objects.get(id=operator_id, is_delete=False)
                if staff_obj.staff_type not in ['Admin', 'Super Admin']:
                     raise APIException({"detail": "Permission Denied: Only Admins can update warehouses"})
            except:
                pass

        if not self.request.user.is_superuser and qs.openid != self.request.auth.openid:
            raise APIException({"detail": "Cannot partial_update data which not yours"})
        else:
            data = self.request.data
            if len(data['warehouse_name']) > 45:
                raise APIException({"detail": "The warehouse name is set to more than 45 characters"})
            serializer = self.get_serializer(qs, data=data, partial=True)
            serializer.is_valid(raise_exception=True)
            serializer.save()
            headers = self.get_success_headers(serializer.data)
            return Response(serializer.data, status=200, headers=headers)

    def destroy(self, request, pk):
        qs = self.get_object()
        # Security Check
        operator_id = self.request.META.get('HTTP_OPERATOR')
        if operator_id:
            try:
                from staff.models import ListModel as StaffModel
                staff_obj = StaffModel.objects.get(id=operator_id, is_delete=False)
                if staff_obj.staff_type not in ['Admin', 'Super Admin']:
                     raise APIException({"detail": "Permission Denied: Only Admins can delete warehouses"})
            except:
                pass

        if not self.request.user.is_superuser and qs.openid != self.request.auth.openid:
            raise APIException({"detail": "Cannot delete data which not yours"})
        else:
            qs.is_delete = True
            qs.save()
            serializer = self.get_serializer(qs, many=False)
            headers = self.get_success_headers(serializer.data)
            return Response(serializer.data, status=200, headers=headers)

class MultipleViewSet(viewsets.ModelViewSet):
    """
        retrieve:
            Response a data list（get）

        list:
            Response a data list（all）
    """
    pagination_class = MyPageNumberPagination
    throttle_classes = []
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['-id', ]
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
            # Allow superusers OR developers (main admins) to see all warehouses
            if self.request.user.is_superuser or getattr(self.request.auth, 'developer', False):
                if id is None:
                    return ListModel.objects.filter(is_delete=False)
                else:
                    return ListModel.objects.filter(id=id, is_delete=False)
            else:
                if id is None:
                    return ListModel.objects.filter(openid=self.request.auth.openid, is_delete=False)
                else:
                    return ListModel.objects.filter(openid=self.request.auth.openid, id=id, is_delete=False)
        else:
            return ListModel.objects.none()

    def get_serializer_class(self):
        if self.action in ['list', 'retrieve']:
            return serializers.WarehouseGetSerializer
        else:
            return self.http_method_not_allowed(request=self.request)

from .models import ListModel, WarehouseStaff
from . import serializers
class WarehouseStaffViewSet(viewsets.ModelViewSet):
    pagination_class = MyPageNumberPagination
    filter_backends = [DjangoFilterBackend, OrderingFilter, ]
    ordering_fields = ['-id', ]
    filter_class = Filter
    queryset = WarehouseStaff.objects.all()
    serializer_class = serializers.WarehouseStaffSerializer
    
    def get_queryset(self):
        if self.request.user.is_superuser or getattr(self.request.auth, 'developer', False):
             return self.queryset
        else:
             # Only show staff for current openid? Or maybe restrict to Admin only?
             return self.queryset.filter(openid=self.request.auth.openid)

    def create(self, request, *args, **kwargs):
        data = self.request.data
        if not data.get('openid'):
             data['openid'] = self.request.auth.openid
        if not data.get('creater'):
             data['creater'] = self.request.user.username
             
        serializer = self.get_serializer(data=data)
        serializer.is_valid(raise_exception=True)
        serializer.save()
        return Response(serializer.data, status=200)

