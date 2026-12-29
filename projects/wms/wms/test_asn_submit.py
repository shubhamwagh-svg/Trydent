import os
import django
import json

os.environ.setdefault('DJANGO_SETTINGS_MODULE', 'greaterwms.settings')
django.setup()

from django.test import RequestFactory
from asn.views import AsnDetailViewSet
from supplier.models import ListModel as supplier
from goods.models import ListModel as goods
from stock.models import StockListModel

# We need an openid to create data
openid = 'test_openid'
if not supplier.objects.filter(openid=openid).exists():
    supplier.objects.create(openid=openid, supplier_name='Test Supplier', supplier_city='Test City', creater='test')

if not goods.objects.filter(openid=openid).exists():
    goods.objects.create(openid=openid, goods_code='TEST001', goods_desc='Test Desc', 
                         goods_weight=1.0, unit_volume=1.0, goods_cost=10.0, creater='test')

# Mock request data
data = {
    "asn_code": "ASN20260311TEST",
    "supplier": "Test Supplier",
    "goods_code": ["TEST001"],
    "goods_qty": [10],
    "goods_type": [""],
    "creater": "admin"
}

# Create a mock authenticated request
class MockRequest:
    def __init__(self, data):
        self.data = data
        self.META = {'HTTP_OPERATOR': '1'}
        self.user = type('User', (), {'is_superuser': True, 'username': 'admin'})()
        self.auth = type('Auth', (), {'openid': openid})()

request = MockRequest(data)

viewset = AsnDetailViewSet()
viewset.request = request
viewset.kwargs = {}
viewset.format_kwarg = None
viewset.action = 'create'

print("Attempting to create ASN detail row...")
try:
    response = viewset.create(request)
    print("Success. Response:", response.data)
except Exception as e:
    print("FAILED with exception:", repr(e))
