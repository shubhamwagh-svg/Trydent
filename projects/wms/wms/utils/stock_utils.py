from stock.models import StockBinModel
from goods.models import ListModel as Goods
from binset.models import ListModel as BinSet
from binsize.models import ListModel as BinSize
from rest_framework.exceptions import APIException

def check_bin_capacity(openid, bin_name, goods_code, qty):
    """
    Check if adding 'qty' of 'goods_code' to 'bin_name' exceeds its total capacity.
    Raises APIException if capacity is exceeded.
    """
    # 1. Get current volume in bin from all goods currently there
    stock_bins = StockBinModel.objects.filter(openid=openid, bin_name=bin_name)
    total_volume = 0
    for stock in stock_bins:
        goods = Goods.objects.filter(openid=openid, goods_code=stock.goods_code, is_delete=False).order_by('-update_time').first()
        if goods:
            vol = goods.unit_volume
            if vol == 0:
                vol = goods.goods_w * goods.goods_d * goods.goods_h
            elif vol < 100:
                # Assume m3 -> mm3
                vol = vol * 1000000000
            total_volume += vol * stock.goods_qty
            
    # 2. Get volume of new goods to be added
    new_goods = Goods.objects.filter(openid=openid, goods_code=goods_code, is_delete=False).order_by('-update_time').first()
    new_volume = 0
    if new_goods:
        vol = new_goods.unit_volume
        if vol == 0:
            vol = new_goods.goods_w * new_goods.goods_d * new_goods.goods_h
        elif vol < 100:
            vol = vol * 1000000000
        new_volume = vol * qty
        
    # 3. Get Bin Size and its Volume
    bin_obj = BinSet.objects.filter(openid=openid, bin_name=bin_name, is_delete=False).first()
    if not bin_obj:
        return 
        
    bin_volume = 0
    bin_size_obj = BinSize.objects.filter(openid=openid, bin_size=bin_obj.bin_size, is_delete=False).order_by('-update_time').first()
    if bin_size_obj:
        bin_volume = bin_size_obj.bin_size_w * bin_size_obj.bin_size_d * bin_size_obj.bin_size_h
        
    # 4. Validate Capacity
    if bin_volume > 0:
        if (total_volume + new_volume) > bin_volume:
             raise APIException({"detail": f"Bin {bin_name} capacity exceeded. [Total Vol: {total_volume}, New Item Vol: {new_volume}, Bin Cap: {bin_volume}]. Please select a larger bin or check dimensions."})
