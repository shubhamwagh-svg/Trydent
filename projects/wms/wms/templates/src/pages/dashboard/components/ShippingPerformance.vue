<template>
  <q-card class="no-shadow" bordered>
    <q-card-section class="q-pa-none">
      <div class="row q-col-gutter-none items-center q-pa-md">
        <div class="col">
          <div class="text-h6">Shipping Performance (Recent Activity)</div>
        </div>
        <div class="col-auto">
           <q-btn-dropdown flat label="Monthly" size="sm" />
           <q-btn flat round icon="more_horiz" size="sm" />
        </div>
      </div>
      <q-separator />
      <q-table
        :data="data"
        :columns="columns"
        row-key="id"
        flat
        :pagination.sync="pagination"
      >
        <template v-slot:body-cell-status="props">
          <q-td :props="props">
            <q-badge :color="getStatusColor(props.value)" :label="props.value" />
          </q-td>
        </template>
         <template v-slot:body-cell-trackingId="props">
          <q-td :props="props" class="text-weight-bold">
            {{ props.value }}
          </q-td>
        </template>
        <template v-slot:body-cell-destination="props">
            <q-td :props="props">
                <div class="row items-center">
                    <q-icon name="place" color="negative" class="q-mr-xs"/>
                    {{ props.value }}
                </div>
            </q-td>
        </template>
      </q-table>
    </q-card-section>
  </q-card>
</template>

<script>
import { getauth } from 'boot/axios_request'

export default {
  name: 'ShippingPerformance',
  data () {
    return {
      data: [],
      pagination: {
        rowsPerPage: 5
      },
      columns: [
        { name: 'trackingId', label: 'Tracking ID (Goods Code)', field: 'goods_code', align: 'left' },
        { name: 'destination', label: 'Location (Bin)', field: 'bin_name', align: 'left' },
        { name: 'customer', label: 'User', field: 'creater', align: 'left' },
        { name: 'date', label: 'Date', field: 'update_time', align: 'left' },
        { name: 'status', label: 'Status (Mode)', field: 'mode_code', align: 'center' }
      ]
    }
  },
  mounted () {
    this.fetchData()
  },
  methods: {
    getStatusColor (status) {
      const s = String(status).toUpperCase()
      if (s === 'SHELF' || s.includes('IN')) return 'green-5'
      if (s === 'PICK' || s.includes('OUT')) return 'orange-5'
      return 'grey-5'
    },
    fetchData () {
      getauth('cyclecount/qtyrecorviewset/?ordering=-update_time', {})
        .then(res => {
           if (res.results && res.results.length > 0) {
              this.data = res.results.slice(0, 10)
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
        { id: 1, goods_code: '#TD605784', bin_name: 'USA', creater: 'Wade Warren', update_time: '2-3 days', mode_code: 'On Delivery' },
        { id: 2, goods_code: '#TD805725', bin_name: 'Canada', creater: 'Jenny Wilson', update_time: '3-5 days', mode_code: 'On Delivery' },
        { id: 3, goods_code: '#TD805726', bin_name: 'German', creater: 'Robert Fox', update_time: '5-7 days', mode_code: 'On Delivery' },
        { id: 4, goods_code: '#TD805727', bin_name: 'Russia', creater: 'Cody Fisher', update_time: '6-9 days', mode_code: 'On Delivery' },
        { id: 5, goods_code: '#TD805729', bin_name: 'Austria', creater: 'Albert Flores', update_time: '9-10 days', mode_code: 'On Delivery' }
      ]
    }
  }
}
</script>
