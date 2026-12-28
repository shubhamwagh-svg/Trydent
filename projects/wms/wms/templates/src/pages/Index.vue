<template>
  <q-page class="flex flex-center column index-page">
    <div class="q-mt-xl text-center slogan-container" style="width: 90%; max-width: 1200px;">
      <div class="slogan-hero title-font">
        <div class="text-white animate-slow-up line-1">Smart Warehouse.</div>
        <div class="text-yellow-7 animate-slow-up line-2">Seamless Operations</div>
      </div>
    </div>

    <div class="q-pb-lg text-center full-width absolute-bottom" style="color: #ffffff; font-size: 16px; text-shadow: 1px 1px 2px rgba(0,0,0,0.5);">
      —— &nbsp;&nbsp; Easy Come &nbsp; Easy Go &nbsp; &nbsp;——
    </div>
  </q-page>
</template>

<style scoped>
@import url('https://fonts.googleapis.com/css2?family=Poppins:wght@700;800;900&family=Inter:wght@400;600&display=swap');

.title-font { font-family: 'Poppins', sans-serif; font-weight: 900; }
.subtitle-font { font-family: 'Poppins', sans-serif; font-weight: 600; }
.body-font { font-family: 'Inter', sans-serif; }

.index-page {
  position: relative;
  overflow: hidden;
  z-index: 1;
}

.index-page::before {
  content: "";
  position: absolute;
  top: 0;
  left: 0;
  right: 0;
  bottom: 0;
  background: linear-gradient(rgba(0, 0, 0, 0.5), rgba(0, 0, 0, 0.5)), 
              url('/statics/img3.png') no-repeat center center;
  background-size: cover;
  filter: blur(5px);
  transform: scale(1.1);
  z-index: -1;
}

.slogan-container {
  padding: 40px;
  border-radius: 20px;
}

.slogan-prefix {
  font-size: 28px;
  text-transform: uppercase;
  letter-spacing: 2px;
  margin-bottom: 10px;
  text-shadow: 2px 2px 4px rgba(0,0,0,0.5);
}

.slogan-hero {
  font-size: 84px;
  line-height: 1.2;
  letter-spacing: -1px;
  text-shadow: 0 10px 30px rgba(0,0,0,0.8), 0 0 10px rgba(0,0,0,0.5);
}

.animate-slow-up {
  opacity: 0;
  animation: slowFadeUp 1.8s cubic-bezier(0.2, 0.8, 0.2, 1) forwards;
}

.line-1 {
  animation-delay: 0.5s;
}

.line-2 {
  animation-delay: 1.5s;
}

@keyframes slowFadeUp {
  from { 
    opacity: 0; 
    transform: translateY(40px) scale(0.95);
  }
  to { 
    opacity: 1; 
    transform: translateY(0) scale(1);
  }
}
</style>

<script>
// import LottieWebCimo from 'components/lottie-web-cimo'
import { database } from '../db/database'
import { Platform, LocalStorage, Screen } from 'quasar'

export default {
  name: 'PageIndex',
  // components: { LottieWebCimo },
  data () {
    return {
      isEnglish: false,
      cleardata: [],
      height: '',
      width: '100%'
    }
  },
  created: function () {
    LocalStorage.set('menulink', '')
    if (this.$q.localStorage.getItem('lang') === 'en-us') {
      this.isEnglish = true
    } else {
      this.isEnglish = false
    }
  },
  mounted: function () {
    var _this = this
    var page = database.getInstance().get().test
    page.toArray().then(res => {
      if (res.length > 0) {
        this.cleardata = []
        page.each(result => {
          this.cleardata.push(result.id)
        })
        page.bulkDelete(this.cleardata)
        this.cleardata = []
      } else {
        page.add({
          id: 1,
          test: 'next'
        })
      }
    })
    if (Platform.is.electron) {
      _this.height = String(Screen.height) + 'px'
    } else {
      _this.height = Screen.height + '' + 'px'
    }
  }
}
</script>
