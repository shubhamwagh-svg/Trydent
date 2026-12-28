import Vue from 'vue'
import VueRouter from 'vue-router'
import routes from './routes'
import { LocalStorage, Notify } from "quasar";

Vue.use(VueRouter)

const originalPush = VueRouter.prototype.push
VueRouter.prototype.push = function (location) {
  try {
    return originalPush.call(this, location).catch(err => err)
  } catch (error) {
    console.error(error)
  }
}

var openid = LocalStorage.getItem('lang')
if (LocalStorage.has('openid')) {
  openid = openid || ''
} else {
  LocalStorage.set('openid', '')
  openid = ''
}

export default function (/* { store, ssrContext } */) {
  const Router = new VueRouter({
    scrollBehavior: () => ({ x: 0, y: 0 }),
    routes,

    // Leave these as they are and change in quasar.conf.js instead!
    // quasar.conf.js -> build -> vueRouterMode
    // quasar.conf.js -> build -> publicPath
    mode: process.env.VUE_ROUTER_MODE,
    base: process.env.VUE_ROUTER_BASE
  })

  Router.beforeEach((to, from, next) => {
    const staffType = LocalStorage.getItem('staff_type') || ''
    const staffFeatures = LocalStorage.getItem('staff_features') || ''
    const featuresList = staffFeatures.split(',')

    const securityMap = {
      dashboard: 'Dashboard',
      inbound: 'Inbound',
      outbound: 'Outbound',
      stock: 'Inventory',
      finance: 'Finance',
      goods: 'GoodsList',
      baseinfo: 'Baseinfo',
      warehouse: 'Warehouse',
      driver: 'Driver',
      uploadcenter: 'Upload',
      downloadcenter: 'Download'
    }

    const pathParts = to.path.split('/').filter(p => p !== '')
    const moduleSegment = pathParts[0]

    if (['Admin', 'Manager'].includes(staffType)) {
      return next()
    }

    if (securityMap[moduleSegment]) {
      const requiredPermission = securityMap[moduleSegment]
      if (!featuresList.includes(requiredPermission)) {
        Notify.create({
          type: 'negative',
          message: `Access Denied: You do not have permission for the ${requiredPermission} module.`,
          icon: 'lock',
          position: 'top'
        })
        return next({ path: '/' })
      }
    }

    next()
  })

  return Router
}
