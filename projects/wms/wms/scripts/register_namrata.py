import os
import django
import sys

# Set up Django environment
sys.path.append(r'c:\inetpub\greaterWMS\wms')
os.environ.setdefault('DJANGO_SETTINGS_MODULE', 'greaterwms.settings')
django.setup()

from django.contrib.auth.models import User
from userprofile.models import Users
from staff.models import ListModel as staff
from utils.md5 import Md5
from django.utils import timezone
import random

def register_user(name, password):
    if User.objects.filter(username=name).exists():
        print(f"User {name} already exists.")
        return

    # Create Django User
    user = User.objects.create_user(username=name, password=password)
    
    # Create GreaterWMS Profile
    transaction_code = Md5.md5(name)
    Users.objects.create(
        user_id=user.id, 
        name=name,
        openid=transaction_code, 
        appid=Md5.md5(name + '1'),
        t_code=Md5.md5(str(timezone.now())),
        developer=1, 
        ip='127.0.0.1'
    )
    
    # Create Staff entry
    check_code = random.randint(1000, 9999)
    staff.objects.create(
        staff_name=name,
        staff_type='Admin',
        check_code=check_code,
        openid=transaction_code
    )
    
    print(f"Successfully registered user {name}")

if __name__ == "__main__":
    register_user('Namrata', 'namu')
