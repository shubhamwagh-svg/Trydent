<template>
  <q-card class="no-shadow" bordered>
    <q-card-section>
      <div class="row items-center justify-between q-mb-md">
        <div class="text-h6">Product Analytics</div>
        <q-btn-group unelevated>
          <q-btn 
            :color="filter === 'day' ? 'primary' : 'grey-3'" 
            :text-color="filter === 'day' ? 'white' : 'black'" 
            label="Day" 
            @click="setFilter('day')" 
            size="sm"
          />
          <q-btn 
            :color="filter === 'week' ? 'primary' : 'grey-3'" 
            :text-color="filter === 'week' ? 'white' : 'black'" 
            label="Week" 
            @click="setFilter('week')" 
            size="sm"
          />
          <q-btn 
            :color="filter === 'month' ? 'primary' : 'grey-3'" 
            :text-color="filter === 'month' ? 'white' : 'black'" 
            label="Month" 
            @click="setFilter('month')" 
            size="sm"
          />
          <q-btn 
            :color="filter === 'year' ? 'primary' : 'grey-3'" 
            :text-color="filter === 'year' ? 'white' : 'black'" 
            label="Year" 
            @click="setFilter('year')" 
            size="sm"
          />
        </q-btn-group>
      </div>

      <!-- Inbound Chart -->
      <div class="q-mb-lg">
        <div class="text-subtitle1 text-weight-bold text-grey-8 q-mb-sm">Inbound Analytics (Receipts)</div>
        <div ref="inboundChart" style="height: 300px;"></div>
      </div>

      <q-separator class="q-my-md" />

      <!-- Outbound Chart -->
      <div>
        <div class="text-subtitle1 text-weight-bold text-grey-8 q-mb-sm">Outbound Analytics (Sales)</div>
        <div ref="outboundChart" style="height: 300px;"></div>
      </div>

      <q-separator class="q-my-md" />

      <!-- Return Chart -->
      <div>
        <div class="text-subtitle1 text-weight-bold text-grey-8 q-mb-sm">Return Analytics</div>
        <div ref="returnChart" style="height: 300px;"></div>
      </div>

    </q-card-section>
  </q-card>
</template>

<script>
import * as echarts from 'echarts'
import { getauth } from 'boot/axios_request'

export default {
  name: 'ProductAnalytics',
  data () {
    return {
      filter: 'day',
      inboundChart: null,
      outboundChart: null,
      returnChart: null
    }
  },
  mounted () {
    this.initCharts()
    this.fetchData()
    window.addEventListener('resize', this.resizeCharts)
  },
  beforeDestroy () {
    window.removeEventListener('resize', this.resizeCharts)
    if (this.inboundChart) this.inboundChart.dispose()
    if (this.outboundChart) this.outboundChart.dispose()
    if (this.returnChart) this.returnChart.dispose()
  },
  methods: {
    setFilter (val) {
      if (this.filter !== val) {
        this.filter = val
        this.fetchData()
      }
    },
    resizeCharts () {
      if (this.inboundChart) this.inboundChart.resize()
      if (this.outboundChart) this.outboundChart.resize()
      if (this.returnChart) this.returnChart.resize()
    },
    initCharts () {
      this.inboundChart = echarts.init(this.$refs.inboundChart)
      this.outboundChart = echarts.init(this.$refs.outboundChart)
      this.returnChart = echarts.init(this.$refs.returnChart)
    },
    fetchData () {
      this.fetchInbound()
      this.fetchOutbound()
      this.fetchReturns()
    },
    fetchInbound () {
      getauth(`dashboard/receipts/?time_filter=${this.filter}`, {})
        .then(res => {
          this.updateChart(this.inboundChart, res, 'Inbound')
        })
        .catch(err => {
          console.error(err)
        })
    },
    fetchOutbound () {
      getauth(`dashboard/sales/?time_filter=${this.filter}`, {})
        .then(res => {
          this.updateChart(this.outboundChart, res, 'Outbound')
        })
        .catch(err => {
          console.error(err)
        })
    },
    fetchReturns () {
      getauth(`dashboard/returns/?time_filter=${this.filter}`, {})
        .then(res => {
          this.updateChart(this.returnChart, res, 'Returns')
        })
        .catch(err => {
          console.error(err)
        })
    },
    updateChart (chart, data, title) {
      const option = {
        tooltip: {
          trigger: 'axis',
          axisPointer: { type: 'cross' }
        },
        grid: {
          right: '20%'
        },
        legend: {
          data: ['Total Cost', 'Total Items']
        },
        xAxis: [
          {
            type: 'category',
            axisTick: { alignWithLabel: true },
            data: data.dates
          }
        ],
        yAxis: [
          {
            type: 'value',
            name: 'Total Cost',
            position: 'left',
            axisLine: { show: true, lineStyle: { color: '#5470C6' } },
            axisLabel: { formatter: '{value}' }
          },
          {
            type: 'value',
            name: 'Total Items',
            position: 'right',
            axisLine: { show: true, lineStyle: { color: '#91CC75' } },
            axisLabel: { formatter: '{value}' }
          }
        ],
        series: [
          {
            name: 'Total Cost',
            type: 'bar', // Using Bar for Cost usually looks good, or Line
            data: data.cost_series,
            itemStyle: { color: '#5470C6' },
            yAxisIndex: 0
          },
          {
            name: 'Total Items',
            type: 'line', // Line for count
            smooth: true,
            data: data.qty_series,
            itemStyle: { color: '#91CC75' },
            yAxisIndex: 1
          }
        ]
      }
      chart.setOption(option)
    }
  }
}
</script>

<style scoped>
</style>
