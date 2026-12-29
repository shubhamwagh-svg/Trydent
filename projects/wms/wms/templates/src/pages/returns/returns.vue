<template>
  <q-page class="flex flex-top">
    <template>
      <div class="q-pa-md">
        <div class="q-gutter-y-md" style="max-width: 100%">
          <q-tabs v-model="detaillink">
            <transition appear enter-active-class="animated zoomIn">
              <q-route-tab
                name="returnrn"
                label="Return"
                icon="img:statics/inbound/asn.png"
                :to="{ name: 'returnrn' }"
                exact
              />
            </transition>
            <transition appear enter-active-class="animated zoomIn">
              <q-route-tab
                name="returnlist"
                label="Return Request"
                icon="assignment_return"
                :to="{ name: 'returnlist' }"
                exact
              />
            </transition>
            <transition appear enter-active-class="animated zoomIn">
              <q-route-tab
                name="returnapproved"
                label="Approved"
                icon="img:statics/inbound/asn.png"
                :to="{ name: 'returnapproved' }"
                exact
              />
            </transition>
            <transition appear enter-active-class="animated zoomIn">
              <q-route-tab
                name="returnrejected"
                label="Rejected"
                icon="img:statics/inbound/asn.png"
                :to="{ name: 'returnrejected' }"
                exact
              />
            </transition>
            <transition appear enter-active-class="animated zoomIn">
              <q-route-tab
                name="returnarrival"
                label="Arrival"
                icon="img:statics/inbound/preloadstock.png"
                :to="{ name: 'returnarrival' }"
                exact
              />
            </transition>
            <transition appear enter-active-class="animated zoomIn">
              <q-route-tab
                name="returninspection"
                label="Inspection"
                icon="img:statics/inbound/presortstock.png"
                :to="{ name: 'returninspection' }"
                exact
              />
            </transition>
            <transition appear enter-active-class="animated zoomIn">
              <q-route-tab
                name="returncompleted"
                label="Completed"
                icon="img:statics/inbound/asnfinish.png"
                :to="{ name: 'returncompleted' }"
                exact
              />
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
export default {
  name: "Pagereturns",
  data() {
    return {
      detaillink: "returnrn",
    };
  },
};
</script>
