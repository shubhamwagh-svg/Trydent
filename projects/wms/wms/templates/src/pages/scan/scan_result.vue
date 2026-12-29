<template>
  <div class="scan-result-container bg-grey-2" style="height: 100vh; overflow: hidden;">
    <q-card class="shadow-24 column no-wrap" style="height: 100%; border-radius: 0;">
      <!-- Header Section -->
      <q-card-section :class="getHeaderClass" class="text-white q-py-md q-px-lg shadow-2 z-top print-hide">
        <div class="row items-center no-wrap">
          <q-avatar size="42px" color="white" text-color="dark" class="q-mr-md shadow-1">
             <q-icon :name="getHeaderIcon" size="24px" />
          </q-avatar>
          <div class="col overflow-hidden">
            <div class="text-h6 text-weight-bold ellipsis">{{ getHeaderTitle }}</div>
            <div class="text-caption opacity-80 ellipsis" style="font-family: monospace;">{{ code || 'Scanning...' }}</div>
          </div>
          <q-btn v-if="mode === 'ASN' || mode === 'DN' || mode === 'RETURN'" flat round dense icon="print" @click="printResult" class="q-ml-sm opacity-80 hover-opacity-100" />
          <q-btn flat round dense icon="close" v-close-popup @click="$router.push('/')" class="q-ml-sm opacity-80 hover-opacity-100" />
        </div>
      </q-card-section>

      <!-- Content Section -->
      <q-card-section class="col scroll q-pa-none bg-grey-2 relative-position print-scroll">
        
        <!-- Loading State -->
        <div v-if="loading" class="column flex-center full-height absolute-full bg-white z-max">
          <q-spinner-dots color="primary" size="4em" />
          <div class="text-grey-7 q-mt-md text-subtitle1">Fetching Details...</div>
        </div>

        <!-- Error State -->
        <div v-else-if="error" class="column flex-center full-height absolute-full bg-white z-max text-negative">
          <q-icon name="error_outline" size="5em" class="q-mb-md" />
          <div class="text-h5 text-weight-bold">Scan Failed</div>
          <div class="text-grey-7 q-px-lg text-center q-mt-sm">{{ error }}</div>
          <q-btn unelevated color="primary" label="Try Again" class="q-mt-xl q-px-xl rounded-borders" @click="fetchDetails" />
        </div>

        <!-- Data Display -->
        <div v-else class="q-pa-md" style="padding-bottom: 80px;">
          
          <!-- GOODS MODE -->
          <div v-if="mode === 'GOODS'" class="animate-fade">
             <q-card flat bordered class="bg-white q-mb-md rounded-borders overflow-hidden">
               <q-card-section class="q-pa-lg">
                 <div class="text-overline text-orange-9 text-weight-bold">PRODUCT DETAILS</div>
                 <div class="text-h5 text-weight-bolder text-dark q-mt-xs">{{ data.goods_desc }}</div>
                 <div class="text-subtitle1 text-grey-8 q-mt-sm font-monospace bg-grey-2 q-px-sm q-py-xs inline-block rounded-borders">{{ data.goods_code }}</div>
               </q-card-section>
               <q-separator />
               <q-list class="q-py-md">
                 <q-item>
                   <q-item-section avatar><q-icon name="apartment" color="orange-8" size="24px" /></q-item-section>
                   <q-item-section>
                     <q-item-label caption class="text-uppercase text-weight-medium">Supplier</q-item-label>
                     <q-item-label class="text-body1 text-dark">{{ data.goods_supplier || 'N/A' }}</q-item-label>
                   </q-item-section>
                 </q-item>
                 <q-item>
                   <q-item-section avatar><q-icon name="branding_watermark" color="orange-8" size="24px" /></q-item-section>
                   <q-item-section>
                     <q-item-label caption class="text-uppercase text-weight-medium">Brand</q-item-label>
                     <q-item-label class="text-body1 text-dark">{{ data.goods_brand || 'N/A' }}</q-item-label>
                   </q-item-section>
                 </q-item>
                 <q-item>
                   <q-item-section avatar><q-icon name="straighten" color="orange-8" size="24px" /></q-item-section>
                   <q-item-section>
                     <q-item-label caption class="text-uppercase text-weight-medium">Specs</q-item-label>
                     <q-item-label class="text-body1 text-dark">{{ data.goods_specs || 'N/A' }}</q-item-label>
                   </q-item-section>
                 </q-item>
               </q-list>
             </q-card>

             <q-card flat class="bg-gradient-orange text-white rounded-borders">
                <q-card-section class="row items-center justify-between q-pa-lg">
                   <div>
                      <div class="text-subtitle2 text-uppercase opacity-80">Current Stock</div>
                      <div class="text-caption opacity-60">On Hand Quantity</div>
                   </div>
                   <div class="text-h3 text-weight-bolder">{{ calculateStock(data) }}</div>
                </q-card-section>
             </q-card>
          </div>

          <!-- ASN MODE -->
          <div v-else-if="mode === 'ASN'" class="animate-fade">
             <!-- Status Banner -->
             <div class="row items-center justify-between q-mb-md">
               <q-badge :color="getAsnStatusColor(data.asn_status)" class="q-py-sm q-px-md text-subtitle2 shadow-1 rounded-borders">
                 <q-icon name="circle" size="8px" class="q-mr-sm" />
                 {{ getAsnStatus(data.asn_status) }}
               </q-badge>
               <div class="text-caption text-grey-7 bg-white q-px-sm q-py-xs rounded-borders shadow-1">
                  <q-icon name="event" class="q-mr-xs" /> {{ data.create_time }}
               </div>
             </div>

             <!-- Info Cards -->
             <div class="row q-col-gutter-sm q-mb-md">
                <div class="col-12 col-sm-6">
                   <q-card flat bordered class="full-height bg-white rounded-borders">
                      <q-card-section>
                         <div class="row items-center q-mb-sm">
                           <q-icon name="store_mall_directory" color="blue-8" size="20px" class="q-mr-sm" />
                           <div class="text-subtitle2 text-uppercase text-blue-9 text-weight-bold">Receiver</div>
                         </div>
                         <div class="text-body1 text-weight-medium text-dark">{{ warehouse_detail.warehouse_name }}</div>
                         <div class="text-caption text-grey-8 q-mt-xs">{{ warehouse_detail.warehouse_city }}</div>
                         <div class="text-caption text-grey-7">{{ warehouse_detail.warehouse_contact }}</div>
                      </q-card-section>
                   </q-card>
                </div>
                <div class="col-12 col-sm-6">
                   <q-card flat bordered class="full-height bg-white rounded-borders">
                      <q-card-section>
                         <div class="row items-center q-mb-sm">
                           <q-icon name="local_shipping" color="orange-8" size="20px" class="q-mr-sm" />
                           <div class="text-subtitle2 text-uppercase text-orange-9 text-weight-bold">Supplier</div>
                         </div>
                         <div class="text-body1 text-weight-medium text-dark">{{ supplier_detail.supplier_name }}</div>
                         <div class="text-caption text-grey-8 q-mt-xs">{{ supplier_detail.supplier_city }}</div>
                         <div class="text-caption text-grey-7">{{ supplier_detail.supplier_contact }}</div>
                      </q-card-section>
                   </q-card>
                </div>
             </div>

             <!-- Summary Stats -->
             <q-card flat bordered class="bg-white q-mb-md rounded-borders">
                <q-card-section class="row justify-between text-center q-pa-md">
                   <div class="col">
                      <div class="text-caption text-uppercase text-grey-6 text-weight-bold">Weight</div>
                      <div class="text-h6 text-dark text-weight-bold q-mt-xs">{{ data.total_weight }} <span class="text-caption text-grey-6">kg</span></div>
                   </div>
                   <div class="q-separator-vertical bg-grey-3" />
                   <div class="col">
                      <div class="text-caption text-uppercase text-grey-6 text-weight-bold">Volume</div>
                      <div class="text-h6 text-dark text-weight-bold q-mt-xs">{{ data.total_volume }} <span class="text-caption text-grey-6">m³</span></div>
                   </div>
                   <div class="q-separator-vertical bg-grey-3" />
                   <div class="col">
                      <div class="text-caption text-uppercase text-grey-6 text-weight-bold">Cost</div>
                      <div class="text-h6 text-primary text-weight-bold q-mt-xs">{{ data.total_cost }}</div>
                   </div>
                </q-card-section>
             </q-card>

             <div class="text-subtitle1 text-weight-bold q-mb-sm q-ml-xs text-dark">Goods List</div>
             <q-table
                :data="details"
                :columns="asnColumns"
                row-key="id"
                flat
                bordered
                class="bg-white sticky-header-table rounded-borders shadow-1"
                :pagination="{ rowsPerPage: 0 }"
                hide-bottom
                :separator="'cell'"
              >
                <template v-slot:header="props">
                   <q-tr :props="props">
                      <q-th v-for="col in props.cols" :key="col.name" :props="props" class="bg-grey-1 text-grey-8 text-weight-bold">
                         {{ col.label }}
                      </q-th>
                   </q-tr>
                </template>
                <template v-slot:body-cell-goods_code="props">
                   <q-td :props="props">
                      <div class="text-weight-bold text-dark">{{ props.row.goods_code }}</div>
                      <div class="text-caption text-grey-7 ellipsis" style="max-width: 140px;" :title="props.row.goods_desc">
                         {{ props.row.goods_desc }}
                      </div>
                   </q-td>
                </template>
                <template v-slot:body-cell-unit_price="props">
                   <q-td :props="props" class="text-right">
                      {{ (props.row.goods_cost / (props.row.goods_qty || 1)).toFixed(2) }}
                   </q-td>
                </template>
                <template v-slot:body-cell-goods_cost="props">
                   <q-td :props="props" class="text-right">
                      <q-badge color="blue-1" text-color="blue-9" class="q-pa-xs">
                         {{ props.row.goods_cost.toFixed(2) }}
                      </q-badge>
                   </q-td>
                </template>
              </q-table>
          </div>

          <!-- DN MODE -->
          <div v-else-if="mode === 'DN'" class="animate-fade">
             <!-- Status Banner -->
             <div class="row items-center justify-between q-mb-md">
               <q-badge :color="getDnStatusColor(data.dn_status)" class="q-py-sm q-px-md text-subtitle2 shadow-1 rounded-borders">
                 <q-icon name="local_shipping" size="14px" class="q-mr-sm" />
                 {{ getDnStatus(data.dn_status) }}
               </q-badge>
               <div class="text-caption text-grey-7 bg-white q-px-sm q-py-xs rounded-borders shadow-1">
                  <q-icon name="event" class="q-mr-xs" /> {{ data.create_time }}
               </div>
             </div>

             <!-- Info Cards -->
             <div class="row q-col-gutter-sm q-mb-md">
                <div class="col-12 col-sm-6">
                   <q-card flat bordered class="full-height bg-white rounded-borders">
                      <q-card-section>
                         <div class="row items-center q-mb-sm">
                           <q-icon name="store_mall_directory" color="purple-8" size="20px" class="q-mr-sm" />
                           <div class="text-subtitle2 text-uppercase text-purple-9 text-weight-bold">Sender</div>
                         </div>
                         <div class="text-body1 text-weight-medium text-dark">{{ warehouse_detail.warehouse_name }}</div>
                         <div class="text-caption text-grey-8 q-mt-xs">{{ warehouse_detail.warehouse_city }}</div>
                         <div class="text-caption text-grey-7">{{ warehouse_detail.warehouse_contact }}</div>
                      </q-card-section>
                   </q-card>
                </div>
                <div class="col-12 col-sm-6">
                   <q-card flat bordered class="full-height bg-white rounded-borders">
                      <q-card-section>
                         <div class="row items-center q-mb-sm">
                           <q-icon name="person_pin" color="teal-8" size="20px" class="q-mr-sm" />
                           <div class="text-subtitle2 text-uppercase text-teal-9 text-weight-bold">Customer</div>
                         </div>
                         <div class="text-body1 text-weight-medium text-dark">{{ customer_detail.customer_name }}</div>
                         <div class="text-caption text-grey-8 q-mt-xs">{{ customer_detail.customer_city }}</div>
                         <div class="text-caption text-grey-7">{{ customer_detail.customer_contact }}</div>
                      </q-card-section>
                   </q-card>
                </div>
             </div>

             <!-- Summary Stats -->
             <q-card flat bordered class="bg-white q-mb-md rounded-borders">
                <q-card-section class="row justify-between text-center q-pa-md">
                   <div class="col">
                      <div class="text-caption text-uppercase text-grey-6 text-weight-bold">Weight</div>
                      <div class="text-h6 text-dark text-weight-bold q-mt-xs">{{ data.total_weight }} <span class="text-caption text-grey-6">kg</span></div>
                   </div>
                   <div class="q-separator-vertical bg-grey-3" />
                   <div class="col">
                      <div class="text-caption text-uppercase text-grey-6 text-weight-bold">Volume</div>
                      <div class="text-h6 text-dark text-weight-bold q-mt-xs">{{ data.total_volume }} <span class="text-caption text-grey-6">m³</span></div>
                   </div>
                   <div class="q-separator-vertical bg-grey-3" />
                   <div class="col">
                      <div class="text-caption text-uppercase text-grey-6 text-weight-bold">Cost</div>
                      <div class="text-h6 text-primary text-weight-bold q-mt-xs">{{ data.total_cost }}</div>
                   </div>
                </q-card-section>
             </q-card>

             <div class="text-subtitle1 text-weight-bold q-mb-sm q-ml-xs text-dark">Goods List</div>
             <q-table
                :data="details"
                :columns="dnColumns"
                row-key="id"
                flat
                bordered
                class="bg-white sticky-header-table rounded-borders shadow-1"
                :pagination="{ rowsPerPage: 0 }"
                hide-bottom
                :separator="'cell'"
              >
                 <template v-slot:header="props">
                   <q-tr :props="props">
                      <q-th v-for="col in props.cols" :key="col.name" :props="props" class="bg-grey-1 text-grey-8 text-weight-bold">
                         {{ col.label }}
                      </q-th>
                   </q-tr>
                </template>
                <template v-slot:body-cell-goods_code="props">
                   <q-td :props="props">
                      <div class="text-weight-bold text-dark">{{ props.row.goods_code }}</div>
                      <div class="text-caption text-grey-7 ellipsis" style="max-width: 140px;" :title="props.row.goods_desc">
                         {{ props.row.goods_desc }}
                      </div>
                   </q-td>
                </template>
                <template v-slot:body-cell-unit_price="props">
                   <q-td :props="props" class="text-right">
                      {{ (props.row.goods_cost / (props.row.goods_qty || 1)).toFixed(2) }}
                   </q-td>
                </template>
                <template v-slot:body-cell-goods_cost="props">
                   <q-td :props="props" class="text-right">
                      <q-badge color="purple-1" text-color="purple-9" class="q-pa-xs">
                         {{ props.row.goods_cost.toFixed(2) }}
                      </q-badge>
                   </q-td>
                </template>
              </q-table>
          </div>

          <!-- RETURN MODE -->
          <div v-else-if="mode === 'RETURN'" class="animate-fade">
             <!-- Status Banner -->
             <div class="row items-center justify-between q-mb-md">
               <q-badge :color="getReturnStatusColor(data.return_status)" class="q-py-sm q-px-md text-subtitle2 shadow-1 rounded-borders">
                 <q-icon name="assignment_return" size="14px" class="q-mr-sm" />
                 {{ getReturnStatus(data.return_status) }}
               </q-badge>
               <div class="column items-end q-gutter-y-xs">
                  <div v-if="data.original_dn_code" class="text-caption text-grey-8 bg-white q-px-sm q-py-xs rounded-borders shadow-1">
                     <span class="text-weight-bold">DN:</span> {{ data.original_dn_code }}
                  </div>
                  <div class="text-caption text-grey-7 bg-white q-px-sm q-py-xs rounded-borders shadow-1">
                     <q-icon name="event" class="q-mr-xs" /> {{ data.create_time }}
                  </div>
               </div>
             </div>

             <!-- Info Cards -->
             <div class="row q-col-gutter-sm q-mb-md">
                <div class="col-12 col-sm-6">
                   <q-card flat bordered class="full-height bg-white rounded-borders">
                      <q-card-section>
                         <div class="row items-center q-mb-sm">
                           <q-icon name="store_mall_directory" color="red-8" size="20px" class="q-mr-sm" />
                           <div class="text-subtitle2 text-uppercase text-red-9 text-weight-bold">Warehouse</div>
                         </div>
                         <div class="text-body1 text-weight-medium text-dark">{{ warehouse_detail.warehouse_name }}</div>
                         <div class="text-caption text-grey-8 q-mt-xs">{{ warehouse_detail.warehouse_city }}</div>
                         <div class="text-caption text-grey-7">{{ warehouse_detail.warehouse_contact }}</div>
                      </q-card-section>
                   </q-card>
                </div>
                <div class="col-12 col-sm-6">
                   <q-card flat bordered class="full-height bg-white rounded-borders">
                      <q-card-section>
                         <div class="row items-center q-mb-sm">
                           <q-icon name="person" color="teal-8" size="20px" class="q-mr-sm" />
                           <div class="text-subtitle2 text-uppercase text-teal-9 text-weight-bold">Customer</div>
                         </div>
                         <div class="text-body1 text-weight-medium text-dark">{{ customer_detail.customer_name }}</div>
                         <div class="text-caption text-grey-8 q-mt-xs">{{ customer_detail.customer_city }}</div>
                         <div class="text-caption text-grey-7">{{ customer_detail.customer_contact }}</div>
                      </q-card-section>
                   </q-card>
                </div>
             </div>

             <!-- Summary Stats -->
             <div class="text-subtitle1 text-weight-bold q-mb-sm q-ml-xs text-dark">Returned Goods</div>
             <q-table
                :data="details"
                :columns="returnColumns"
                row-key="id"
                flat
                bordered
                class="bg-white sticky-header-table rounded-borders shadow-1"
                :pagination="{ rowsPerPage: 0 }"
                hide-bottom
                :separator="'cell'"
              >
                 <template v-slot:header="props">
                   <q-tr :props="props">
                      <q-th v-for="col in props.cols" :key="col.name" :props="props" class="bg-grey-1 text-grey-8 text-weight-bold">
                         {{ col.label }}
                      </q-th>
                   </q-tr>
                </template>
                <template v-slot:body-cell-goods_code="props">
                   <q-td :props="props">
                      <div class="text-weight-bold text-dark">{{ props.row.goods_code }}</div>
                      <div class="text-caption text-grey-7 ellipsis" style="max-width: 140px;" :title="props.row.goods_desc">
                         {{ props.row.goods_desc }}
                      </div>
                   </q-td>
                </template>
                <template v-slot:body-cell-unit_price="props">
                   <q-td :props="props" class="text-right">
                      {{ (props.row.unit_price || 0).toFixed(2) }}
                   </q-td>
                </template>
                <template v-slot:body-cell-total_price="props">
                   <q-td :props="props" class="text-right">
                      <q-badge color="red-1" text-color="red-9" class="q-pa-xs">
                         {{ (props.row.total_price || 0).toFixed(2) }}
                      </q-badge>
                   </q-td>
                </template>
              </q-table>
          </div>

          <!-- BINSET MODE -->
          <div v-else-if="mode === 'BINSET'" class="animate-fade">
             <q-card flat bordered class="bg-white q-mb-md text-center q-py-xl rounded-borders overflow-hidden relative-position">
                <div class="absolute-top bg-teal-1 full-width" style="height: 50%;"></div>
                <q-avatar size="100px" color="white" text-color="teal" class="shadow-3 relative-position">
                   <q-icon name="shelves" size="50px" />
                </q-avatar>
                <div class="text-h4 text-weight-bolder text-teal-9 q-mt-md relative-position">{{ data.bin_name }}</div>
                <div class="text-subtitle1 text-grey-7 relative-position">Bin Location</div>
             </q-card>

             <q-list bordered class="bg-white rounded-borders shadow-1">
               <q-item class="q-py-md">
                <q-item-section avatar><q-avatar icon="aspect_ratio" color="grey-1" text-color="grey-8" /></q-item-section>
                <q-item-section>
                  <q-item-label caption class="text-uppercase text-weight-bold">Bin Size</q-item-label>
                  <q-item-label class="text-h6">{{ data.bin_size }}</q-item-label>
                </q-item-section>
              </q-item>
              <q-separator inset />
              <q-item class="q-py-md">
                <q-item-section avatar><q-avatar icon="category" color="grey-1" text-color="grey-8" /></q-item-section>
                <q-item-section>
                   <q-item-label caption class="text-uppercase text-weight-bold">Bin Property</q-item-label>
                  <q-item-label class="text-h6">{{ data.bin_property }}</q-item-label>
                </q-item-section>
              </q-item>
              <q-separator inset />
               <q-item class="q-py-md">
                <q-item-section avatar>
                   <q-avatar :icon="data.empty_label ? 'check_circle' : 'cancel'" :color="data.empty_label ? 'green-1' : 'red-1'" :text-color="data.empty_label ? 'positive' : 'negative'" />
                </q-item-section>
                <q-item-section>
                   <q-item-label caption class="text-uppercase text-weight-bold">Status</q-item-label>
                  <q-item-label class="text-h6" :class="data.empty_label ? 'text-positive' : 'text-negative'">
                     {{ data.empty_label ? 'Empty' : 'Occupied' }}
                  </q-item-label>
                </q-item-section>
              </q-item>
              <q-separator inset />
              <q-item class="q-py-md">
                <q-item-section avatar><q-avatar icon="person" color="grey-1" text-color="grey-8" /></q-item-section>
                      <div class="text-h6">{{ data.creater }}</div>
                </q-item-section>
              </q-item>
             </q-list>
          </div>
           
           <div v-if="mode === 'BINSET'" class="q-ma-md animate-fade">
              <div class="text-subtitle1 text-weight-bold q-mb-sm q-ml-xs text-dark">Stock Info</div>
              <q-card flat bordered class="bg-white rounded-borders q-mb-md">
                 <q-card-section class="q-pa-md">
                    <div class="row justify-between items-center text-subtitle1">
                       <span class="text-grey-8">Total Qty:</span>
                       <span class="text-weight-bold">{{ data.stock_info ? data.stock_info.total_qty : 0 }}</span>
                    </div>
                    <q-separator class="q-my-sm" />
                    <div class="row justify-between items-center text-subtitle1">
                       <span class="text-grey-8">Usage:</span>
                       <span class="text-weight-bold text-primary">{{ data.stock_info ? data.stock_info.capacity_usage : 'N/A' }}</span>
                    </div>
                 </q-card-section>
              </q-card>

              <q-table
                v-if="data.stock_info && data.stock_info.goods_list.length > 0"
                :data="data.stock_info.goods_list"
                :columns="binColumns"
                row-key="goods_code"
                flat
                bordered
                class="bg-white sticky-header-table rounded-borders shadow-1"
                :pagination="{ rowsPerPage: 0 }"
                hide-bottom
                :separator="'cell'"
              />
              <div v-else class="text-center text-grey-6 q-pa-md">No goods in this bin.</div>
           </div>

          <!-- UNKNOWN MODE -->
          <!-- <div v-else class="column flex-center q-pt-xl text-grey-5">
            <q-icon name="help_outline" size="6em" class="q-mb-md" />
            <div class="text-h5 text-grey-6 text-weight-bold">Unknown Scan Type</div>
            <div class="text-subtitle1 q-mt-sm">Mode: {{ mode }}</div>
            <div class="text-caption font-monospace bg-grey-3 q-px-sm q-py-xs rounded-borders q-mt-xs">{{ code }}</div>
          </div> -->
        </div>
      </q-card-section>
    </q-card>
  </div>
</template>

<script>
import { getauth } from 'boot/axios_request'

export default {
  name: 'ScanResult',
  data () {
    return {
      bar_code: '',
      loading: true,
      error: null,
      mode: null,
      code: null,
      data: {},
      details: [],
      supplier_detail: {},
      customer_detail: {},
      warehouse_detail: {},
      asnColumns: [
        { name: 'goods_code', required: true, label: 'Goods', align: 'left', field: 'goods_code' },
        { name: 'goods_qty', label: 'Qty', field: 'goods_qty', align: 'center' },
        { name: 'unit_price', label: 'Price', field: 'unit_price', align: 'right' },
        { name: 'goods_cost', label: 'Total', field: 'goods_cost', align: 'right' }
      ],
      dnColumns: [
        { name: 'goods_code', required: true, label: 'Goods', align: 'left', field: 'goods_code' },
        { name: 'goods_qty', label: 'Qty', field: 'goods_qty', align: 'center' },
        { name: 'pick_qty', label: 'Pick', field: 'pick_qty', align: 'center' },
        { name: 'unit_price', label: 'Price', field: 'unit_price', align: 'right' },
        { name: 'goods_cost', label: 'Total', field: 'goods_cost', align: 'right' }
      ],
      binColumns: [
         { name: 'goods_code', label: 'Goods Code', field: 'goods_code', align: 'left' },
         { name: 'goods_qty', label: 'Qty', field: 'goods_qty', align: 'center' }
      ],
      returnColumns: [
        { name: 'goods_code', required: true, label: 'Goods', align: 'left', field: 'goods_code' },
        { name: 'goods_qty', label: 'Qty', field: 'goods_qty', align: 'center' },
        { name: 'goods_actual_qty', label: 'Act Qty', field: 'goods_actual_qty', align: 'center' },
        { name: 'goods_damage_qty', label: 'Dmg Qty', field: 'goods_damage_qty', align: 'center' },
        { name: 'reason_code', label: 'Reason', field: 'reason_code', align: 'center' },
        { name: 'unit_price', label: 'Price', field: 'unit_price', align: 'right' },
        { name: 'total_price', label: 'Total', field: 'total_price', align: 'right' }
      ]
    }
  },
  computed: {
    getHeaderTitle () {
      const map = {
        'GOODS': 'Product Scan',
        'ASN': 'Inbound Order',
        'DN': 'Outbound Order',
        'BINSET': 'Bin Location',
        'RETURN': 'Return Order'
      }
      return map[this.mode] || 'Scan Result'
    },
    getHeaderClass () {
      const map = {
        'GOODS': 'bg-gradient-orange',
        'ASN': 'bg-gradient-blue',
        'DN': 'bg-gradient-purple',
        'BINSET': 'bg-gradient-teal',
        'RETURN': 'bg-gradient-red'
      }
      return map[this.mode] || 'bg-dark'
    },
    getHeaderIcon () {
       const map = {
        'GOODS': 'inventory_2',
        'ASN': 'input',
        'DN': 'local_shipping',
        'BINSET': 'shelves',
        'RETURN': 'assignment_return'
      }
      return map[this.mode] || 'qr_code_scanner'
    }
  },
  methods: {
    printResult () {
      window.print()
    },
    calculateStock (goods) {
       return 'N/A' // Placeholder
    },
    getAsnStatus (status) {
      const map = {
        1: 'Pre Load',
        2: 'Pre Sort', 
        3: 'Sorted',
        4: 'Partially Received',
        5: 'Fully Received'
      }
      return map[status] || status
    },
    getAsnStatusColor (status) {
       const map = {
        1: 'grey', 2: 'orange', 3: 'blue', 4: 'teal', 5: 'positive'
       }
       return map[status] || 'grey'
    },
    getDnStatus (status) {
       const map = {
        1: 'Pre Pick',
        2: 'Pre Load',
        3: 'Loaded',
        4: 'Dispatched',
        5: 'POD'
      }
      return map[status] || status
    },
    getDnStatusColor (status) {
       const map = {
        1: 'grey', 2: 'orange', 3: 'blue', 4: 'deep-purple', 5: 'positive'
       }
       return map[status] || 'grey'
    },
    getReturnStatus (status) {
       const map = {
        1: 'Requested',
        2: 'Approved',
        3: 'Arrived',
        4: 'Inspecting',
        5: 'Completed',
        6: 'Rejected'
      }
      return map[status] || status
    },
    getReturnStatusColor (status) {
       const map = {
        1: 'grey', 2: 'orange', 3: 'blue', 4: 'teal', 5: 'positive', 6: 'negative'
       }
       return map[status] || 'grey'
    },
    fetchDetails () {
      const _this = this
      _this.error = null
      _this.loading = true
      getauth('scanner/list/' + _this.bar_code + '/')
        .then(res => {
          console.log('Scanner response:', res)
          _this.mode = res.mode
          _this.code = res.code
          
          if (_this.mode === 'GOODS') {
             _this.fetchGoodsDetails(_this.code)
          } else if (_this.mode === 'ASN') {
             _this.fetchAsnDetails(_this.code)
          } else if (_this.mode === 'DN') {
             _this.fetchDnDetails(_this.code)
          } else if (_this.mode === 'BINSET') {
             _this.fetchBinsetDetails(_this.code) 
          } else if (_this.mode === 'RETURN') {
             _this.fetchReturnDetails(_this.code)
          } else {
             _this.error = 'Unknown barcode type: ' + _this.mode + '. Server Response: ' + JSON.stringify(res)
             _this.loading = false
          }
        })
        .catch(err => {
          console.error(err)
          if (err.response && err.response.status === 401) {
             _this.error = 'Unauthorized. Redirecting...'
             setTimeout(() => {
                _this.$router.push('/')
             }, 1500)
          } else {
             _this.error = 'Invalid Barcode or Server Error'
          }
          _this.loading = false
        })
    },
    fetchGoodsDetails(code) {
       const _this = this
       getauth('goods/?goods_code=' + code)
         .then(res => {
            if (res.results && res.results.length > 0) {
               _this.data = res.results[0]
            } else {
               _this.error = 'Goods not found'
            }
            _this.loading = false
         })
         .catch(err => {
            _this.error = 'Failed to fetch goods details'
            _this.loading = false
         })
    },
    fetchAsnDetails(code) {
       const _this = this
       getauth('asn/list/?asn_code=' + code)
         .then(res => {
            if (res.results && res.results.length > 0) {
               _this.data = res.results[0]
               getauth('asn/viewprint/' + _this.data.id + '/')
                 .then(detailRes => {
                    _this.details = detailRes.asn_detail
                    _this.supplier_detail = detailRes.supplier_detail || {}
                    _this.warehouse_detail = detailRes.warehouse_detail || {}
                    _this.loading = false
                 })
            } else {
               _this.error = 'ASN not found'
               _this.loading = false
            }
         })
         .catch(err => {
            _this.error = 'Failed to fetch ASN details'
            _this.loading = false
         })
    },
    fetchDnDetails(code) {
       const _this = this
       getauth('dn/list/?dn_code=' + code)
         .then(res => {
            if (res.results && res.results.length > 0) {
               _this.data = res.results[0]
               getauth('dn/viewprint/' + _this.data.id + '/')
                 .then(detailRes => {
                    _this.details = detailRes.dn_detail
                    _this.customer_detail = detailRes.customer_detail || {}
                    _this.warehouse_detail = detailRes.warehouse_detail || {}
                    _this.loading = false
                 })
            } else {
                _this.error = 'DN not found'
                _this.loading = false
            }
         })
         .catch(err => {
            _this.error = 'Failed to fetch DN details'
            _this.loading = false
         })
    },
    fetchBinsetDetails(code) {
       const _this = this
       getauth('binset/?bin_name=' + code)
          .then(res => {
             if (res.results && res.results.length > 0) {
                _this.data = res.results[0]
             } else {
                _this.error = 'Bin not found'
             }
             _this.loading = false
          })
          .catch(err => {
             _this.error = 'Failed to fetch Bin details'
             _this.loading = false
          })
    },
    fetchReturnDetails(code) {
       const _this = this
       getauth('returns/list/?return_code=' + code)
         .then(res => {
            if (res.results && res.results.length > 0) {
               _this.data = res.results[0]
               getauth('returns/viewprint/' + _this.data.id + '/')
                 .then(detailRes => {
                    _this.details = detailRes.return_detail
                    _this.customer_detail = detailRes.customer_detail || {}
                    _this.warehouse_detail = detailRes.warehouse_detail || {}
                    // Ensure the header data keys match what we use in template
                    // ReturnListModel has total_weight, total_volume etc.
                    _this.loading = false
                 })
            } else {
                _this.error = 'Return Order not found'
                _this.loading = false
            }
         })
         .catch(err => {
            _this.error = 'Failed to fetch Return details'
            _this.loading = false
         })
    }
  },
  mounted () {
    if (this.$route.query.bar_code) {
      this.bar_code = this.$route.query.bar_code
      this.fetchDetails()
    } else {
      this.error = 'No barcode provided'
      this.loading = false
    }
  }
}
</script>

<style scoped>
.scan-result-container {
  font-family: 'Inter', 'Roboto', sans-serif;
}
.animate-fade {
   animation: fadeIn 0.4s ease-out;
}
@keyframes fadeIn {
   from { opacity: 0; transform: translateY(10px); }
   to { opacity: 1; transform: translateY(0); }
}
.bg-gradient-orange {
   background: linear-gradient(135deg, #f57c00 0%, #e65100 100%);
}
.bg-gradient-blue {
   background: linear-gradient(135deg, #1976d2 0%, #0d47a1 100%);
}
.bg-gradient-purple {
   background: linear-gradient(135deg, #7b1fa2 0%, #4a148c 100%);
}
.bg-gradient-teal {
   background: linear-gradient(135deg, #00796b 0%, #004d40 100%);
}
.bg-gradient-red {
   background: linear-gradient(135deg, #c62828 0%, #b71c1c 100%);
}
.font-monospace {
   font-family: 'Roboto Mono', monospace;
}
.opacity-80 { opacity: 0.8; }
.opacity-60 { opacity: 0.6; }
.hover-opacity-100:hover { opacity: 1; }
.z-top { z-index: 10; }
.z-max { z-index: 9999; }

/* Table overrides to stick header */
.sticky-header-table {
  /* height: 100%; */
}
.sticky-header-table ::v-deep .q-table__top,
.sticky-header-table ::v-deep .q-table__bottom,
.sticky-header-table ::v-deep thead tr:first-child th {
  /* bg color is important for th; just specify one */
  background-color: #f5f5f5;
}
.sticky-header-table thead tr th {
  position: sticky;
  z-index: 1;
}
.sticky-header-table thead tr:first-child th {
  top: 0;
}
</style>

<style>
/* Global Print Styles */
@media print {
  /* Hide Quasar Main Layout Elements */
  .q-header,
  .q-drawer,
  .q-footer,
  .q-drawer-container,
  .q-layout-header {
    display: none !important;
  }

  /* Reset Page Container margins/padding to fill page */
  .q-page-container {
    padding-top: 0 !important;
    padding-left: 0 !important;
    padding-right: 0 !important;
    margin: 0 !important;
  }

  /* Ensure Scan Result Container is visible and full width */
  .scan-result-container {
     position: absolute;
     top: 0;
     left: 0;
     width: 100vw;
     min-height: 100vh;
     height: auto !important;
     overflow: visible !important;
     z-index: 9999;
     background-color: white !important; /* Save Ink/Ensure Contrast */
  }
  
  /* Hide internal elements marked with print-hide */
  .print-hide {
    display: none !important;
  }

  /* Remove Card Styling for Print */
  .q-card {
     box-shadow: none !important;
     border: none !important;
  }

  /* Allow scrolling container to expand */
  .print-scroll {
    overflow: visible !important;
    height: auto !important;
    max-height: none !important;
  }

  /* Ensure Text is Black */
  body {
    color: black !important;
  }
}
</style>
