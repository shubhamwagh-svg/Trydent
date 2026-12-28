from django.http import JsonResponse
from utils.fbmsg import FBMsg
from django.contrib import auth
from django.contrib.auth.models import User
import json
from userprofile.models import Users
from staff.models import ListModel as staff

def login(request, *args, **kwargs):
    post_data = json.loads(request.body.decode())
    data = {
        "name": post_data.get('name'),
        "password": post_data.get('password'),
    }
    ip = request.META.get('HTTP_X_FORWARDED_FOR') if request.META.get(
        'HTTP_X_FORWARDED_FOR') else request.META.get('REMOTE_ADDR')
    if User.objects.filter(username=str(data['name'])).exists():
        user = auth.authenticate(username=str(data['name']), password=str(data['password']))
        if user is None:
            err_ret = FBMsg.err_ret()
            err_ret['data'] = data
            return JsonResponse(err_ret)
        else:
            auth.login(request, user)
            # Fix 1: Select Primary Profile/Context first
            user_detail = Users.objects.filter(user_id=user.id, link_to_id=0).first()
            if not user_detail:
                 user_detail = Users.objects.filter(user_id=user.id).first()
            
            # Fix 2: Safety lookup for Staff using username as fallback if profile name mismatch
            staff_obj = staff.objects.filter(openid=user_detail.openid, staff_name=str(user_detail.name)).first()
            if not staff_obj:
                 staff_obj = staff.objects.filter(openid=user_detail.openid, staff_name=str(user.username)).first()
                 
            if staff_obj:
                 staff_id = staff_obj.id
            else:
                 # Fallback to prevent 500 error if no staff found
                 staff_id = 0 

            data = {
                "name": data['name'],
                'openid': user_detail.openid,
                "user_id": staff_id
            }
            ret = FBMsg.ret()
            ret['ip'] = ip
            ret['data'] = data
            return JsonResponse(ret)
    else:
        err_ret = FBMsg.err_ret()
        err_ret['ip'] = ip
        err_ret['data'] = data
        return JsonResponse(err_ret)
