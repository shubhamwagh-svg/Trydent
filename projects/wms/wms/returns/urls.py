from django.urls import path
from . import views

urlpatterns = [
    path('list/', views.ReturnListViewSet.as_view({"get": "list", "post": "create"}), name="return_list"),
    path('list/<int:pk>/', views.ReturnListViewSet.as_view({"get": "retrieve", "delete": "destroy"}), name="return_list_detail"),
    path('detail/', views.ReturnDetailViewSet.as_view({"get": "list", "post": "create"}), name="return_detail"),
    path('arrival/<int:pk>/', views.ReturnArrivalViewSet.as_view({"post": "create"}), name="return_arrival"),
    path('approve/<int:pk>/', views.ReturnApproveViewSet.as_view({"post": "create"}), name="return_approve"),
    path('reject/<int:pk>/', views.ReturnRejectViewSet.as_view({"post": "create"}), name="return_reject"),
    path('inspection/<int:pk>/', views.ReturnInspectionViewSet.as_view({"post": "create"}), name="return_inspection"),
    path('putaway/<int:pk>/', views.ReturnPutawayViewSet.as_view({"post": "create"}), name="return_putaway"),
    path('viewprint/<int:pk>/', views.ReturnViewPrintViewSet.as_view({"get": "retrieve"}), name="return_viewprint"),
]
