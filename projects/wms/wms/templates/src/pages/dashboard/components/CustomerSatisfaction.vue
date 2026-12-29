<template>
  <q-card class="no-shadow" bordered>
    <q-card-section>
       <div class="row items-center justify-between">
        <div class="text-h6">Customer Satisfaction</div>
        <q-btn flat round icon="more_horiz" size="sm" />
      </div>
    </q-card-section>
    <q-card-section style="height: 300px" class="flex flex-center">
        <div style="position: relative; width: 100%; height: 100%;">
             <IEcharts :option="chartOption" :resizable="true" />
             <div class="absolute-center text-center">
                 <div class="text-h4 text-weight-bold">960</div>
                 <div class="text-caption text-grey">Reviews</div>
             </div>
        </div>
    </q-card-section>
    <q-card-section>
         <div class="row items-center justify-between q-mb-sm">
             <div class="row items-center"><div style="width: 4px; height: 15px; background: #2196f3; margin-right: 5px;"></div> Satisfied</div>
             <div class="text-weight-bold">75%</div>
         </div>
         <div class="row items-center justify-between q-mb-sm">
             <div class="row items-center"><div style="width: 4px; height: 15px; background: #ff9800; margin-right: 5px;"></div> Neutral</div>
             <div class="text-weight-bold">15%</div>
         </div>
         <div class="row items-center justify-between">
             <div class="row items-center"><div style="width: 4px; height: 15px; background: #f44336; margin-right: 5px;"></div> Dissatisfied</div>
             <div class="text-weight-bold">10%</div>
         </div>
    </q-card-section>
  </q-card>
</template>

<script>
import IEcharts from 'vue-echarts-v3/src/full.js'

export default {
  name: 'CustomerSatisfaction',
  components: {
    IEcharts
  },
  data () {
    return {
      chartOption: {
        tooltip: {
            trigger: 'item'
        },
        series: [
            {
                name: 'Satisfaction',
                type: 'pie',
                radius: ['60%', '80%'],
                avoidLabelOverlap: false,
                label: {
                    show: false,
                    position: 'center'
                },
                itemStyle: {
                    borderRadius: 10,
                    borderColor: '#fff',
                    borderWidth: 2
                },
                labelLine: {
                    show: false
                },
                data: [
                    { value: 750, name: 'Satisfied', itemStyle: { color: '#2196f3' } },
                    { value: 150, name: 'Neutral', itemStyle: { color: '#ff9800' } },
                    { value: 100, name: 'Dissatisfied', itemStyle: { color: '#f44336' } }
                ]
            }
        ]
      }
    }
  }
}
</script>
