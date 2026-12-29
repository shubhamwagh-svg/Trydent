<template>
  <q-page class="flex flex-top">
<template>
  <div class="q-pa-md">
    <div class="q-gutter-y-md" style="max-width: 100%">
      <q-tabs
        v-model="detaillink"
      >
        <transition appear enter-active-class="animated zoomIn">
          <q-route-tab v-if="staff_type === 'Admin'" name="warehouseset" :label="$t('warehouse.warehouse')" icon="img:statics/warehouse/warehouseset.png" :to="{ name: 'warehouseset' }" exact/>
        </transition>
        <transition appear enter-active-class="animated zoomIn">
          <q-route-tab name="binset" :label="$t('warehouse.binset')" icon="img:statics/warehouse/binset.png" :to="{ name: 'binset' }" exact/>
        </transition>
        <transition appear enter-active-class="animated zoomIn">
          <q-route-tab name="binsize" :label="$t('warehouse.binsize')" icon="img:statics/warehouse/binsize.png" :to="{ name: 'binsize' }" exact/>
        </transition>
        <transition appear enter-active-class="animated zoomIn">
          <q-route-tab name="property" :label="$t('warehouse.property')" icon="img:statics/warehouse/property.png" :to="{ name: 'property' }" exact/>
        </transition>
      </q-tabs>
    </div>
  </div>
</template>
    <div class="main-table">
      <router-view />
    </div>
  </q-page>
</template>

<script>
import { LocalStorage } from 'quasar'

export default {
  name: 'Pagewarehouse',
  data () {
    return {
      detaillink: 'warehouseset',
      staff_type: ''
    }
  },
  created () {
    if (LocalStorage.has('staff_type')) {
      this.staff_type = LocalStorage.getItem('staff_type')
    } else {
      this.staff_type = ''
    }
  },
  methods: {
  }
}
</script>
