<template>
  <q-card class="no-shadow" bordered>
    <q-card-section>
      <div class="row items-center justify-between">
        <div class="text-h6">Stock Availability</div>
        <q-btn flat round icon="more_horiz" size="sm" />
      </div>
      <div class="text-h4 text-weight-bold q-my-md">{{ totalStock }}</div>
      <div class="text-subtitle2 text-grey">Current Stock Level</div>

      <div class="q-my-md">
        <div class="row q-gutter-x-xs">
          <div class="col" :style="{ backgroundColor: '#2196f3', height: '10px' }"></div>
          <div class="col" :style="{ backgroundColor: '#ff9800', height: '10px' }"></div>
          <div class="col" :style="{ backgroundColor: '#f44336', height: '10px' }"></div>
        </div>
        <div class="row justify-between text-caption q-mt-sm">
            <div class="row items-center"><q-badge color="primary" rounded class="q-mr-xs" /> Available</div>
            <div class="row items-center"><q-badge color="warning" rounded class="q-mr-xs" /> Low Stock</div>
            <div class="row items-center"><q-badge color="negative" rounded class="q-mr-xs" /> Out of Stock</div>
        </div>
      </div>

      <q-list separator>
        <q-item v-for="item in stockCategories" :key="item.name">
          <q-item-section>
             <q-item-label class="text-weight-bold">{{ item.name }}</q-item-label>
          </q-item-section>
          <q-item-section side>
            <div class="text-weight-bold">{{ item.count }} Unit</div>
          </q-item-section>
          <q-item-section side>
             <q-badge :color="item.statusColor" :label="item.status" />
          </q-item-section>
        </q-item>
      </q-list>
    </q-card-section>
  </q-card>
</template>

<script>
import { getauth } from 'boot/axios_request'

export default {
  name: 'StockAvailability',
  data () {
    return {
      totalStock: 0,
      stockCategories: []
    }
  },
  mounted () {
    this.fetchData()
  },
  methods: {
    fetchData () {
      getauth('stock/list/', {})
        .then(res => {
          if (res.results && res.results.length > 0) {
              const results = res.results
              this.totalStock = results.reduce((acc, curr) => acc + (curr.goods_qty || 0), 0)
              this.stockCategories = results.slice(0, 4).map(item => ({
                name: item.goods_desc || item.goods_code,
                count: item.goods_qty,
                status: item.goods_qty > 0 ? 'In Stock' : 'Out of Stock',
                statusColor: item.goods_qty > 10 ? 'positive' : (item.goods_qty > 0 ? 'warning' : 'negative')
              }))
          } else {
             this.useMockData()
          }
        })
        .catch(err => {
          console.error(err)
          this.useMockData()
        })
    },
    useMockData () {
       this.totalStock = 800
       this.stockCategories = [
           { name: 'Surgical', count: 800, status: 'In Stock', statusColor: 'positive' },
           { name: 'Medicine', count: 90, status: 'Minimum', statusColor: 'warning' },
           { name: 'Equipment', count: 0, status: 'Out of stock', statusColor: 'negative' }
       ]
    }
  }
}
</script>
