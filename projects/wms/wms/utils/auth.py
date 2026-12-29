from userprofile.models import Users
from rest_framework.exceptions import APIException

class Authtication(object):
    def authenticate(self, request):
        if request.path in ['/api/docs/', '/api/debug/', '/api/']:
            return (False, None)
        else:
            token = request.META.get('HTTP_TOKEN')
            if token:
                if Users.objects.filter(openid__exact=str(token)).exists():
                    user = Users.objects.filter(openid__exact=str(token)).first()
                    try:
                        from django.contrib.auth.models import User
                        django_user = User.objects.get(id=user.user_id)
                        return (django_user, user)
                    except:
                         return (True, user)
                else:
                    operator = request.META.get('HTTP_OPERATOR')
                    if operator:
                        try:
                            from staff.models import ListModel as Staff
                            from django.contrib.auth.models import User
                            
                            staff_obj = Staff.objects.filter(id=operator).first()
                            if staff_obj:
                                user_profile = Users.objects.filter(name=staff_obj.staff_name).first()
                                if user_profile:
                                    django_user = User.objects.get(id=user_profile.user_id)
                                    if django_user.is_superuser:
                                        virtual_user = Users()
                                        virtual_user.openid = token
                                        virtual_user.name = django_user.username
                                        virtual_user.user_id = django_user.id
                                        # Propagate developer flag
                                        virtual_user.developer = getattr(user_profile, 'developer', True)
                                        return (django_user, virtual_user)
                        except:
                            pass
                    
                    # Debug Info Construction
                    debug_msg = "User Does Not Exists"
                    if operator:
                        debug_msg += f" (Op: {operator})"
                        try:
                             from staff.models import ListModel as Staff
                             s = Staff.objects.filter(id=operator).first()
                             if s:
                                 debug_msg += f" (Staff: {s.staff_name})"
                                 u = Users.objects.filter(name=s.staff_name).first()
                                 if not u:
                                     debug_msg += " (User Profile Not Found)"
                                 else:
                                     debug_msg += f" (User Found: {u.id})"
                             else:
                                 debug_msg += " (Staff Not Found)"
                        except:
                            pass

                    raise APIException({"detail": debug_msg})
            else:
                raise APIException({"detail": "Please Add Token To Your Request Headers"})

    def authenticate_header(self, request):
        pass
