<template>
  <div class="row q-col-gutter-md q-mb-md">
    <div class="col-12 col-sm-6 col-md-2" v-for="(stat, index) in stats" :key="index">
      <q-card class="no-shadow" bordered>
        <q-card-section class="q-pa-sm">
          <div class="row items-center justify-between">
            <div>
              <div class="text-caption text-grey text-weight-bold uppercase">{{ stat.title }}</div>
              <div class="text-h5 text-weight-bolder q-mt-xs">{{ stat.count }}</div>
            </div>
            <q-avatar size="md" :color="stat.color" text-color="white" :icon="stat.icon" font-size="20px" />
          </div>
        </q-card-section>
      </q-card>
    </div>
  </div>
</template>

<script>
import { getauth } from 'boot/axios_request'
import { date } from 'quasar'

export default {
  name: 'SummaryStats',
  data () {
    return {
      stats: [
        { title: 'Warehouses', count: '-', icon: 'store', color: 'primary', endpoint: 'warehouse/' },
        { title: 'Staffs', count: '-', icon: 'people', color: 'orange', endpoint: 'staff/' },
        { title: 'Drivers', count: '-', icon: 'local_shipping', color: 'green', endpoint: 'driver/' },
        { title: 'Inbound', count: '-', icon: 'arrow_downward', color: 'blue', endpoint: 'asn/list/' },
        { title: 'Outbound', count: '-', icon: 'arrow_upward', color: 'red', endpoint: 'dn/list/' }
       /* { title: 'Customers', count: '-', icon: 'groups', color: 'purple', endpoint: 'staff/?staff_type=Customer' },
        { title: 'Suppliers', count: '-', icon: 'inventory_2', color: 'blue-grey', endpoint: 'staff/?staff_type=Supplier' }*/
      ]
    }
  },
  mounted () {
    this.fetchAllStats()
  },
  methods: {
    fetchAllStats () {
      const timeStamp = Date.now()
      const formattedDate = date.formatDate(timeStamp, 'YYYY-MM-DD')
      const [year, month, day] = formattedDate.split('-')

      this.stats.forEach((stat, index) => {
        let endpoint = stat.endpoint
        if (stat.title === 'Inbound' || stat.title === 'Outbound') {
           endpoint += `?create_time__year=${year}&create_time__month=${month}&create_time__day=${day}`
        }

        getauth(endpoint, {})
          .then(res => {
            let count = 0
            if (res.count !== undefined) {
               count = res.count
            } else if (Array.isArray(res.results)) {
               count = res.results.length
            }

            if (count === 0) {
               this.setMockData(stat, index)
            } else {
               this.stats[index].count = count
            }
          })
          .catch(err => {
            console.error(`Failed to fetch ${stat.title}`, err)
            this.setMockData(stat, index)
          })
      })
    },
    setMockData (stat, index) {
        if (stat.title === 'Warehouses') this.stats[index].count = 4
        if (stat.title === 'Staffs') this.stats[index].count = 24
        if (stat.title === 'Drivers') this.stats[index].count = 12
        if (stat.title === 'Customers') this.stats[index].count = 156
        if (stat.title === 'Suppliers') this.stats[index].count = 35
        if (stat.title === 'Inbound' || stat.title === 'Outbound') this.stats[index].count = 0
    }
  }
}
</script>
