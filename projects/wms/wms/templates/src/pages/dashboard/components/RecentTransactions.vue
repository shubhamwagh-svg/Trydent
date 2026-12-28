<template>
  <q-card class="no-shadow" bordered>
    <q-card-section>
       <div class="row items-center justify-between">
        <div class="text-h6">Recent Transactions</div>
        <div class="col-auto">
            <q-btn-dropdown flat label="Sort by" size="sm" class="q-mr-sm" />
            <q-btn-dropdown flat label="Filter" size="sm" />
        </div>
      </div>
      <q-table
        :data="data"
        :columns="columns"
        row-key="id"
        flat
        hide-bottom
      >
        <template v-slot:body-cell-status="props">
          <q-td :props="props">
            <q-badge :color="getStatusObj(props.row).color" :label="getStatusObj(props.row).label" outline />
          </q-td>
        </template>
         <template v-slot:body-cell-category="props">
          <q-td :props="props" class="text-weight-bold">
            {{ props.value }}
          </q-td>
        </template>
        <template v-slot:body-cell-supplier="props">
             <q-td :props="props">
                <q-chip size="sm" color="blue-1" text-color="primary">{{ props.value.substring(0,2).toUpperCase() }}</q-chip> {{ props.value }}
            </q-td>
        </template>
      </q-table>
    </q-card-section>
  </q-card>
</template>

<script>
import { getauth } from 'boot/axios_request'

export default {
  name: 'RecentTransactions',
  data () {
    return {
      data: [],
      columns: [
        { name: 'category', label: 'Item Name', field: 'goods_desc', align: 'left' },
        { name: 'type', label: 'Type', field: 'goods_code', align: 'left' },
        { name: 'supplier', label: 'Supplier/User', field: 'creater', align: 'left' },
        { name: 'status', label: 'Stock Status', field: 'goods_qty', align: 'center' }
      ]
    }
  },
  mounted () {
    this.fetchData()
  },
  methods: {
    getStatusObj (row) {
      if (row.goods_qty > 20) return { label: 'In Stock', color: 'positive' }
      if (row.goods_qty > 0) return { label: 'Low Stock', color: 'warning' }
      return { label: 'Out of Stock', color: 'negative' }
    },
    fetchData () {
      getauth('cyclecount/qtyrecorviewset/?ordering=-update_time', {})
        .then(res => {
           if (res.results && res.results.length > 0) {
              this.data = res.results.slice(0, 5)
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
      this.data = [
        { id: 1, goods_desc: 'Surgical Mask', goods_code: 'MED-001', creater: 'HealthMed Ltd.', goods_qty: 50 },
        { id: 2, goods_desc: 'Latex Gloves', goods_code: 'MED-002', creater: 'SafeHands Inc.', goods_qty: 120 },
        { id: 3, goods_desc: 'Antibacterial Gel', goods_code: 'HYG-001', creater: 'CleanLife', goods_qty: 5 },
        { id: 4, goods_desc: 'Thermometer', goods_code: 'DEV-001', creater: 'MediTech', goods_qty: 15 },
        { id: 5, goods_desc: 'Bandages', goods_code: 'F-AID-001', creater: 'QuickFix', goods_qty: 200 }
      ]
    }
  }
}
</script>
