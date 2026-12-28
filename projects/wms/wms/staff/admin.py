from django.contrib import admin
from .models import ListModel


class StaffAdmin(admin.ModelAdmin):
    # We use 'openid' because that is the real field name
    list_display = ['staff_name', 'staff_type', 'openid', 'create_time']
    fields = ['staff_name', 'staff_type', 'openid', 'check_code']


admin.site.register(ListModel, StaffAdmin)
