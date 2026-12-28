<template>
  <q-card class="no-shadow" bordered>
    <q-card-section>
       <div class="row items-center justify-between">
        <div class="text-h6">Real-time tracking</div>
        <q-btn flat round icon="more_horiz" size="sm" />
      </div>
    </q-card-section>
    <q-card-section>
        <q-card flat class="bg-blue-1 q-pa-sm q-mb-md">
            <div class="row items-center justify-between">
                <div class="text-caption text-primary"><q-icon name="local_shipping" /> Estimated Order Delivery</div>
                <div class="text-caption text-primary">11 June 2026</div>
            </div>
        </q-card>

        <div class="row q-mb-md">
            <div class="col">
                <div class="text-weight-bold">From</div>
                <div class="text-caption text-grey">1901 Thornridge Cir.</div>
                <div class="text-caption text-grey">Shiloh, Hawaii 81063</div>
            </div>
             <div class="col text-right">
                <div class="text-weight-bold">To</div>
                <div class="text-caption text-grey">8591 Elgin St. Celina,</div>
                <div class="text-caption text-grey">Delaware 10299</div>
            </div>
        </div>

        <q-item class="bg-grey-2 rounded-borders q-mb-md">
            <q-item-section avatar>
                <q-avatar icon="directions_car" color="primary" text-color="white" />
            </q-item-section>
            <q-item-section>
                <q-item-label class="text-weight-bold">{{ vehicleName }}</q-item-label>
                <q-item-label caption>Truck - 4FRG652</q-item-label>
            </q-item-section>
        </q-item>

        <q-timeline color="primary" layout="dense">
            <q-timeline-entry icon="radio_button_checked" title="In Transit" subtitle="09 July 2025 08:00 AM">
                <div class="text-caption text-grey">2118 Thornridge Cir. Syracuse, Connecticut 35624</div>
            </q-timeline-entry>
            <q-timeline-entry icon="radio_button_unchecked" title="Delivery" subtitle="10 July 2025 08:00 AM">
                 <div class="text-caption text-grey">4517 Washington Ave. Manchester, Kentucky 39495</div>
            </q-timeline-entry>
             <q-timeline-entry icon="radio_button_unchecked" title="Order Delivered" subtitle="12 July 2025 08:00 AM">
            </q-timeline-entry>
        </q-timeline>

    </q-card-section>
  </q-card>
</template>

<script>
import { getauth } from 'boot/axios_request'

export default {
  name: 'RealTimeTracking',
  data () {
    return {
      vehicleName: 'Freightliner Cascadia'
    }
  },
  mounted () {
      // Could fetch real user name or something here
  }
}
</script>
