<template>
  <q-page class="q-pa-md bg-grey-2">
    <div :style="{ height: height, overflowY: 'auto', overflowX: 'hidden' }" class="scroll-container">
      <div style="max-width: 1600px; margin: 0 auto;">
        
        <!-- Summary Stats Row -->
        <SummaryStats />

        <div class="row q-col-gutter-md">
          <!-- Left Column -->
          <div class="col-12 col-md-8">
            <div class="q-mb-md">
              <ShippingPerformance />
            </div>
            <div class="q-mb-md">
              <ProductAnalytics />
            </div>
            <div>
              <RecentTransactions />
            </div>
          </div>

          <!-- Right Column -->
          <div class="col-12 col-md-4">
            <div class="q-mb-md">
              <StockAvailability />
            </div>
            <div class="q-mb-md">
              <CustomerSatisfaction />
            </div>
            <!-- <div>
              <RealTimeTracking />
            </div> -->
          </div>
        </div>
      </div>
    </div>
  </q-page>
</template>

<script>
import SummaryStats from './components/SummaryStats.vue'
import ShippingPerformance from './components/ShippingPerformance.vue'
import StockAvailability from './components/StockAvailability.vue'
import ProductAnalytics from './components/ProductAnalytics.vue'
import CustomerSatisfaction from './components/CustomerSatisfaction.vue'
//import RealTimeTracking from './components/RealTimeTracking.vue'
import RecentTransactions from './components/RecentTransactions.vue'

export default {
  name: 'Pagedashboard',
  components: {
    SummaryStats,
    ShippingPerformance,
    StockAvailability,
    ProductAnalytics,
    CustomerSatisfaction,
    // RealTimeTracking,
    RecentTransactions
  },
  data () {
    return {
      height: ''
    }
  },
  mounted () {
    this.setHeight()
    window.addEventListener('resize', this.setHeight)
  },
  beforeDestroy () {
    window.removeEventListener('resize', this.setHeight)
  },
  methods: {
    setHeight () {
      if (this.$q.platform.is.electron) {
        this.height = String(this.$q.screen.height - 110) + 'px'
      } else {
        this.height = (this.$q.screen.height - 110) + 'px'
      }
    }
  }
}
</script>
