<template>
  <div>
    <transition appear enter-active-class="animated fadeIn">
      <q-table
        class="my-sticky-header-column-table shadow-24"
        :data="table_list"
        row-key="id"
        :separator="separator"
        :loading="loading"
        :filter="filter"
        :columns="columns"
        hide-bottom
        :pagination.sync="pagination"
        no-data-label="No data"
        no-results-label="No data you want"
        :table-style="{ height: height }"
        flat
        bordered
      >
        <template v-slot:top>
          <q-btn-group push>
            <q-btn :label="$t('new scann Outbound')" icon="add" @click="newFormOpen()">
              <q-tooltip
                content-class="bg-amber text-black shadow-4"
                :offset="[10, 10]"
                content-style="font-size: 12px"
                >{{ $t("newtip") }}</q-tooltip
              >
            </q-btn>
            <q-btn :label="$t('refresh')" icon="refresh" @click="reFresh()">
              <q-tooltip
                content-class="bg-amber text-black shadow-4"
                :offset="[10, 10]"
                content-style="font-size: 12px"
                >{{ $t("refreshtip") }}</q-tooltip
              >
            </q-btn>
            <q-btn
              :label="$t('release')"
              icon="img:statics/outbound/orderrelease.png"
              @click="orderreleaseAllData()"
            >
              <q-tooltip
                content-class="bg-amber text-black shadow-4"
                :offset="[10, 10]"
                content-style="font-size: 12px"
                >{{ $t("releaseallorder") }}</q-tooltip
              >
            </q-btn>
          </q-btn-group>
          <q-space />
          <q-input
            outlined
            rounded
            dense
            debounce="300"
            color="primary"
            v-model="filter"
            :placeholder="$t('search')"
            @input="getSearchList()"
            @keyup.enter="getSearchList()"
          >
            <template v-slot:append>
              <q-icon name="search" @click="getSearchList()" />
            </template>
          </q-input>
        </template>
        <template v-slot:body="props">
          <q-tr :props="props">
            <q-td key="dn_code" :props="props">{{ props.row.dn_code }}</q-td>
            <q-td key="dn_status" :props="props">{{
              props.row.dn_status
            }}</q-td>
            <q-td key="goods_type" :props="props">{{
              props.row.goods_type
            }}</q-td>
            <q-td key="goods_image" :props="props">
              <q-icon
                name="visibility"
                size="sm"
                class="cursor-pointer text-primary"
                v-if="props.row.goods_image"
                @click="viewImage(props.row.goods_image)"
              />
            </q-td>
            <q-td key="total_weight" :props="props">{{
              props.row.total_weight.toFixed(4)
            }}</q-td>
            <q-td key="total_volume" :props="props">{{
              props.row.total_volume.toFixed(4)
            }}</q-td>
            <q-td key="customer" :props="props">{{ props.row.customer }}</q-td>
            <q-td key="creater" :props="props">{{ props.row.creater }}</q-td>
            <q-td key="create_time" :props="props">{{
              props.row.create_time
            }}</q-td>
            <q-td key="update_time" :props="props">{{
              props.row.update_time
            }}</q-td>
            <q-td key="action" :props="props" style="width: 200px">
              <q-btn
                round
                flat
                push
                color="info"
                icon="visibility"
                @click="viewData(props.row)"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("printthisdn") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="positive"
                icon="img:statics/outbound/order.png"
                @click="neworderData(props.row)"
                v-if="props.row.dn_status_code == 1"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("confirmorder") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="positive"
                icon="img:statics/outbound/orderrelease.png"
                @click="orderreleaseData(props.row)"
                v-if="props.row.dn_status_code == 2"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("releaseorder") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="secondary"
                icon="print"
                @click="PrintPickingList(props.row)"
                v-if="props.row.dn_status_code == 3"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("print") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="purple"
                icon="img:statics/outbound/picked.png"
                @click="pickedData(props.row)"
                v-if="props.row.dn_status_code == 3"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("confirmpicked") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="dark"
                icon="rv_hookup"
                @click="DispatchDN(props.row)"
                v-if="props.row.dn_status_code == 4"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("dispatch") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="info"
                icon="img:statics/outbound/receiving.png"
                @click="PODData(props.row)"
                v-if="props.row.dn_status_code == 5"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("outbound.pod") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="purple"
                icon="edit"
                @click="editData(props.row)"
                v-if="props.row.dn_status_code == 1"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("edit") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="dark"
                icon="delete"
                @click="deleteData(props.row)"
                v-if="props.row.dn_status_code == 1"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("delete") }}</q-tooltip
                >
              </q-btn>
            </q-td>
            <template v-if="props.row.transportation_fee.detail && props.row.transportation_fee.detail.length > 0">
              <q-tooltip
                content-class="bg-amber text-black shadow-4"
                :offset="[10, 10]"
                content-style="font-size: 12px"
              >
                <q-list>
                  <div
                    v-for="(transportation_fee, index) in props.row
                      .transportation_fee.detail"
                    :key="index"
                  >
                    <q-item v-ripple>
                      <q-item-section>
                        <q-item-label>{{
                          transportation_fee.transportation_supplier
                        }}</q-item-label>
                        <q-item-label
                          >{{ $t("estimate") }}:
                          {{
                            transportation_fee.transportation_cost
                          }}</q-item-label
                        >
                      </q-item-section>
                    </q-item>
                  </div>
                </q-list>
              </q-tooltip>
            </template>
          </q-tr>
        </template>
      </q-table>
    </transition>
    <template>
      <div v-show="max !== 0" class="q-pa-lg flex flex-center">
        <div>{{ total }}</div>
        <q-pagination
          v-model="current"
          color="black"
          :max="max"
          :max-pages="6"
          boundary-links
          @click="getList()"
        />
        <div>
          <input
            v-model="paginationIpt"
            @blur="changePageEnter"
            @keyup.enter="changePageEnter"
            style="width: 60px; text-align: center"
          />
        </div>
      </div>
      <div v-show="max === 0" class="q-pa-lg flex flex-center">
        <q-btn flat push color="dark" :label="$t('no_data')"></q-btn>
      </div>
    </template>
    <q-dialog v-model="newForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ newFormData.dn_code }}</div>
          <q-space />
          <q-btn
            flat
            round
            dense
            icon="list"
            @click="scan_only_mode = !scan_only_mode"
          >
            <q-tooltip>{{
              scan_only_mode ? "Switch to Manual" : "Switch to Scan"
            }}</q-tooltip>
          </q-btn>
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{
              $t("index.close")
            }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section class="q-py-none" v-if="!isEdit && scan_only_mode">
          <div class="column items-center justify-center q-pa-xl">
            <q-btn
              round
              size="50px"
              color="primary"
              icon="qr_code_scanner"
              @click="openLiveScanner('autofill_append')"
            >
              <q-tooltip>Scan Goods</q-tooltip>
            </q-btn>
            <div class="text-h6 q-mt-md">Scan Goods to Create DN</div>
            <div class="text-caption text-grey">
              Products will be added automatically
            </div>
            <div
              class="q-mt-md"
              v-if="goodsFormData.length > 0 && goodsFormData[0].code !== ''"
            >
              <q-chip outline color="primary" text-color="primary" icon="check">
                Scanned Items:
                {{ goodsFormData.filter((i) => i.code !== "").length }}
              </q-chip>
            </div>
          </div>
          <div class="row justify-center q-pb-md text-center">
            <q-btn
              flat
              dense
              color="secondary"
              icon="cloud_upload"
              label="UPLOAD QR IMAGE"
              @click="$refs.qrFileInput.click()"
            />
            <q-file
              v-model="qr_image_file"
              style="display: none"
              ref="qrFileInput"
              accept="image/*"
              @input="processQRImage"
            />
          </div>
        </q-card-section>

        <!-- Traditional Section (visible when mode is off or editing) -->
        <q-card-section style="max-height: 450px; width: 500px" class="scroll" v-if="isEdit || !scan_only_mode">
          <div class="row items-center q-mb-md">
            <div class="text-subtitle2 text-weight-bold">{{ $t('baseinfo.view_customer.customer_name') }}:</div>
            <q-space />
         </div>

          <q-select
            filled
            use-input
            fill-input
            hide-selected
            input-debounce="0"
            dense
            outlined
            square
            v-model="newFormData.customer"
            :options="customer_list"
            @filter="filterFnS"
            :label="$t('baseinfo.view_customer.customer_name')"
            style="margin-bottom: 20px"
            :rules="[(val) => (val && val.length > 0) || error1]"
          />

          <div
            v-for="(item, index) in goodsFormData"
            :key="index"
            class="q-pa-sm q-mb-md rounded-borders"
            style="background-color: #f9f9f9; border: 1px solid #e0e0e0;"
          >
            <!-- Good Header -->
            <div class="row items-center q-mb-sm">
              <div class="text-subtitle2 text-weight-bold text-primary">
                {{ $t('goods.view_goodslist.goods_code') }} #{{ index + 1 }}
              </div>
              <q-space />
              <q-btn
                v-if="goodsFormData.length > 1"
                flat
                dense
                round
                color="negative"
                icon="delete"
                @click="removeGoodsRow(index)"
              >
                <q-tooltip content-class="bg-amber text-black shadow-4">{{
                  $t("delete")
                }}</q-tooltip>
              </q-btn>
            </div>

            <div class="row q-col-gutter-xs">
              <div class="col-8">
                <q-select
                  dense
                  outlined
                  square
                  use-input
                  hide-selected
                  fill-input
                  v-model="item.code"
                  :label="$t('goods.view_goodslist.goods_code')"
                  :options="options"
                  @focus="getFocus(index)"
                  @input-value="(val) => setOptions(val, index)"
                  @filter="filterFn"
                >
                  <template v-slot:append>
                    <q-icon name="photo_camera" class="cursor-pointer text-primary" @click="openLiveScanner('autofill_row', index)" />
                  </template>
                </q-select>
              </div>
              <div class="col-4">
                <q-input
                  dense
                  outlined
                  square
                  v-model.number="item.qty"
                  type="number"
                  hide-bottom-space
                  :label="$t('stock.view_stocklist.goods_qty')"
                  :rules="[ val => val && val > 0 && val <= 1000000 || '']"
                  @input="checkStock(index)"
                >
                  <q-tooltip v-if="!item.qty || item.qty < 1 || item.qty > 1000000" content-class="bg-warning text-black">
                    Qty must be between 1 and 1,000,000
                  </q-tooltip>
                </q-input>
              </div>
            </div>
            
            <div class="row q-col-gutter-xs q-mt-xs">
              <div class="col-6">
                <q-select
                  dense
                  outlined
                  square
                  v-model="item.type"
                  :options="goodsclass_list"
                  label="Goods Type"
                />
              </div>
              <div class="col-6">
                <q-file
                  dense
                  outlined
                  square
                  v-model="item.image_file"
                  label="Image"
                  accept="image/*"
                  @input="processImage($event, index)"
                  class="full-width"
                />
              </div>
            </div>

            <div v-if="item.image" class="q-mt-xs text-center border-grey-3 rounded-borders q-pa-xs">
              <q-img
                :src="item.image.startsWith('data:') || item.image.startsWith('http') ? item.image : baseurl + item.image"
                style="width: 40px; height: 40px; border-radius: 4px"
                @click="viewImage(item.image.startsWith('data:') || item.image.startsWith('http') ? item.image : baseurl + item.image)"
                class="cursor-pointer shadow-1"
              />
            </div>
          </div>

          <div class="text-center q-mt-sm">
            <q-btn flat push color="primary" label="Add Product Line" icon="add_circle" @click="addGoodsRow()" />
          </div>
        </q-card-section>
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn
            color="white"
            text-color="black"
            style="margin-right: 25px"
            @click="isEdit ? editDataCancel() : newDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn
            color="primary"
            @click="isEdit ? editDataSubmit() : newDataSubmit()"
            >{{ $t("submit") }}</q-btn
          >
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="deleteForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ $t("delete") }}</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{
              $t("index.close")
            }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section
          style="max-height: 325px; width: 400px"
          class="scroll"
          >{{ $t("deletetip") }}</q-card-section
        >
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn
            color="white"
            text-color="black"
            style="margin-right: 25px"
            @click="deleteDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="deleteDataSubmit()">{{
            $t("submit")
          }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="neworderForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ $t("confirmorder") }}</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{
              $t("index.close")
            }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section
          style="max-height: 325px; width: 400px"
          class="scroll"
          >{{ $t("deletetip") }}</q-card-section
        >
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn
            color="white"
            text-color="black"
            style="margin-right: 25px"
            @click="neworderDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="neworderDataSubmit()">{{
            $t("submit")
          }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="orderreleaseForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ $t("releaseorder") }}</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{
              $t("index.close")
            }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section
          style="max-height: 325px; width: 400px"
          class="scroll"
          >{{ $t("deletetip") }}</q-card-section
        >
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn
            color="white"
            text-color="black"
            style="margin-right: 25px"
            @click="orderreleaseDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="orderreleaseDataSubmit()">{{
            $t("submit")
          }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="viewForm">
      <q-card id="printMe" style="min-width: 800px">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ viewdn }} - Invoice Preview</div>
          <q-space />
        </q-bar>
        <q-card-section>
          <div class="row q-mb-md">
            <div class="col-8">
              <div class="text-h6" style="font-weight: bold">
                OUTBOUND INVOICE / DELIVERY NOTE
              </div>
              <div class="text-subtitle1">
                Invoice No: {{ dn_property.dn_code }}
              </div>
              <div class="text-subtitle1">
                Date: {{ dn_property.create_time }}
              </div>
            </div>
            <div class="col-4 text-right">
              <img :src="bar_code" style="width: 100px; height: 100px" />
            </div>
          </div>
          <q-separator />
          <div class="row q-mt-md">
            <div class="col-6">
              <div class="text-subtitle2 text-weight-bold">SENDER (FROM):</div>
              <div class="text-body2">
                {{ warehouse_detail.warehouse_name }}
              </div>
              <div class="text-caption">
                {{ warehouse_detail.warehouse_city }}
                {{ warehouse_detail.warehouse_address }}
              </div>
              <div class="text-caption">
                Tel: {{ warehouse_detail.warehouse_contact }}
              </div>
            </div>
            <div class="col-6 text-right">
              <div class="text-subtitle2 text-weight-bold">CUSTOMER (TO):</div>
              <div class="text-body2">{{ customer_detail.customer_name }}</div>
              <div class="text-caption">
                {{ customer_detail.customer_city }}
                {{ customer_detail.customer_address }}
              </div>
              <div class="text-caption">
                Tel: {{ customer_detail.customer_contact }}
              </div>
            </div>
          </div>
        </q-card-section>
        <q-markup-table flat bordered>
          <thead>
            <tr>
              <th class="text-left">Description</th>
              <th class="text-left">
                {{ $t("goods.view_goodslist.goods_code") }}
              </th>
              <th class="text-right">Qty</th>
              <!-- <th class="text-right">
                {{ $t("outbound.view_dn.total_weight") }} (KG)
              </th> -->
              <th class="text-right">Unit Price (₹)</th>
              <th class="text-right">Amount (₹)</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="(view, index) in viewprint_table" :key="index">
              <td class="text-left">{{ view.goods_desc }}</td>
              <td class="text-left">{{ view.goods_code }}</td>
              <td class="text-right">{{ view.goods_qty }}</td>
              <!-- <td class="text-right">{{ view.goods_weight }}</td> -->
              <td class="text-right">
                ₹
                {{
                  view.goods_cost
                    ? (view.goods_cost / view.goods_qty).toFixed(2)
                    : "0.00"
                }}
              </td>
              <td class="text-right">
                ₹ {{ view.goods_cost ? view.goods_cost.toFixed(2) : "0.00" }}
              </td>
            </tr>
            <tr>
              <td colspan="4" class="text-right text-weight-bold">Sub Total</td>
              <td colspan="2" class="text-right text-weight-bold">
                ₹
                {{
                  dn_property.total_cost
                    ? dn_property.total_cost.toFixed(2)
                    : "0.00"
                }}
              </td>
            </tr>
            <tr>
              <td colspan="4" class="text-right text-weight-bold">
                Grand Total
              </td>
              <td
                colspan="2"
                class="text-right text-weight-bold"
                style="font-size: 1.2em"
              >
                ₹
                {{
                  dn_property.total_cost
                    ? dn_property.total_cost.toFixed(2)
                    : "0.00"
                }}
              </td>
            </tr>
          </tbody>
        </q-markup-table>
        <div class="q-pa-md text-center text-caption text-grey">
          This is a computer generated invoice.
        </div>
      </q-card>
      <div style="float: right; padding: 15px 15px 15px 0">
        <q-btn color="primary" icon="print" v-print="printObj"
          >Print Invoice</q-btn
        >
      </div>
    </q-dialog>
    <q-dialog v-model="viewPLForm">
      <q-card id="printPL">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ $t("print") }}</div>
          <q-space />
        </q-bar>
        <div class="col-4" style="margin-top: 5%">
          <img :src="bar_code" style="width: 21%; margin-left: 70%" />
        </div>
        <q-markup-table>
          <thead>
            <tr>
              <th class="text-left">{{ $t("outbound.view_dn.dn_code") }}</th>
              <th class="text-right">
                {{ $t("warehouse.view_binset.bin_name") }}
              </th>
              <th class="text-right">
                {{ $t("goods.view_goodslist.goods_code") }}
              </th>
              <th class="text-right">{{ $t("outbound.pickstock") }}</th>
              <th class="text-right">{{ $t("outbound.pickedstock") }}</th>
              <th class="text-right">Comments</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="(view, index) in pickinglist_print_table" :key="index">
              <td class="text-left">{{ view.dn_code }}</td>
              <td class="text-right">{{ view.bin_name }}</td>
              <td class="text-right">{{ view.goods_code }}</td>
              <td class="text-right">{{ view.pick_qty }}</td>
              <td class="text-right" v-show="picklist_check === 0"></td>
              <td class="text-right" v-show="picklist_check > 0">
                {{ view.picked_qty }}
              </td>
              <td class="text-right"></td>
            </tr>
          </tbody>
        </q-markup-table>
      </q-card>
      <div style="float: right; padding: 15px 15px 15px 0">
        <q-btn color="primary" icon="print" v-print="printPL">print</q-btn>
      </div>
    </q-dialog>
    <q-dialog v-model="pickedForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ pickFormData.dn_code }}</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{
              $t("index.close")
            }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section style="max-height: 325px; width: 400px" class="scroll">
          <q-input
            dense
            outlined
            square
            debounce="500"
            disable
            readonly
            v-model="pickFormData.customer"
            :label="$t('baseinfo.view_customer.customer_name')"
            style="margin-bottom: 5px"
          />
          <div v-for="(item, index) in pickFormData.goodsData" :key="index">
            <q-input
              dense
              outlined
              square
              bottom-slots
              type="number"
              v-model="item.pick_qty"
              :label="item.goods_code"
            >
              <template v-slot:append>
                {{ item.bin_name }}
              </template>
            </q-input>
          </div>
        </q-card-section>
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn
            color="white"
            text-color="black"
            style="margin-right: 25px"
            @click="pickedDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="pickedDataSubmit()">{{
            $t("submit")
          }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="dispatchForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ dispatchFormData.dn_code }}</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{
              $t("index.close")
            }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section style="max-height: 325px; width: 400px" class="scroll">
          <q-select
            dense
            outlined
            square
            use-input
            hide-selected
            fill-input
            v-model="dispatchFormData.driver"
            :label="$t('driver.view_driver.driver_name')"
            :options="driver_options"
            @filter="filterFnDispatch"
            autofocus
            @keyup.enter="dispatchDataSubmit()"
          >
            <template v-slot:no-option>
              <q-item
                ><q-item-section class="text-grey"
                  >No results</q-item-section
                ></q-item
              >
            </template>
            <template v-if="dispatchFormData.driver" v-slot:append>
              <q-icon
                name="cancel"
                @click.stop="dispatchFormData.driver = ''"
                class="cursor-pointer"
              />
            </template>
          </q-select>
        </q-card-section>
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn
            color="white"
            text-color="black"
            style="margin-right: 25px"
            @click="dispatchDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="dispatchDataSubmit()">{{
            $t("submit")
          }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="podForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ $t("outbound.dn") }}: {{ podFormData.dn_code }}</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{
              $t("index.close")
            }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section style="max-height: 325px; width: 400px" class="scroll">
          {{ $t("baseinfo.customer") }}: {{ podFormData.customer }}
          <div v-for="(item, index) in podFormData.goodsData" :key="index">
            <q-input
              dense
              outlined
              square
              debounce="500"
              v-model.number="item.intransit_qty"
              type="number"
              :label="$t('outbound.view_dn.delivery_actual_qty')"
              style="margin-bottom: 5px"
              :error-message="error2"
              :error="isError1"
              :rules="[validate1]"
            >
              <template v-slot:after>
                <q-input
                  dense
                  outlined
                  square
                  debounce="500"
                  v-model.number="item.delivery_damage_qty"
                  type="number"
                  :label="$t('outbound.view_dn.delivery_damage_qty')"
                  style="margin-top: 11%"
                  :error-message="error2"
                  :error="isError2"
                />
              </template>
            </q-input>
          </div>
        </q-card-section>
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn
            color="white"
            text-color="black"
            style="margin-right: 25px"
            @click="PODDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="PODDataSubmit()">{{
            $t("submit")
          }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="viewImageForm">
      <q-card class="shadow-24" style="max-width: 90vw; max-height: 90vh">
        <q-btn dense flat icon="close" v-close-popup class="float-right z-top">
          <q-tooltip content-class="bg-amber text-black shadow-4">{{
            $t("index.close")
          }}</q-tooltip>
        </q-btn>
        <q-img
          :src="viewImageUrl"
          style="min-width: 50vw; max-width: 90vw; max-height: 90vh"
          contain
        />
      </q-card>
    </q-dialog>
    <q-dialog v-model="inventory_warning_dialog">
      <q-card class="shadow-24">
        <q-bar class="bg-amber text-black rounded-borders" style="height: 50px">
          <div>Notice</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{ $t("index.close") }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section style="max-height: 325px; width: 400px" class="scroll">
          {{ inventory_warning_message }}
        </q-card-section>
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn color="primary" v-close-popup>{{ $t("submit") }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="show_autofill_scan">
      <q-card style="width: 300px">
        <q-card-section class="row items-center q-pb-none">
          <div class="text-h6">Scan Product Code</div>
          <q-space />
          <q-btn icon="close" flat round dense v-close-popup />
        </q-card-section>
        <q-card-section>
          <q-input
            ref="autofillScanInput"
            v-model="autofill_scan"
            outlined
            dense
            label="Scan Barcode"
            autofocus
            @keyup.enter="current_scan_row === -1 ? onAutofillScanSubmit() : onRowScanSubmit()"
          />
        </q-card-section>
      </q-card>
    </q-dialog>

    <q-dialog v-model="liveScannerVisible" persistent @hide="closeLiveScanner">
      <q-card style="min-width: 350px">
        <q-bar class="bg-primary text-white">
          <div>Live Camera Scanner</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip>Close</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section>
          <q-select
            v-model="selectedCamera"
            :options="cameras"
            option-label="label"
            label="Select Camera"
            outlined
            dense
            @input="switchCamera"
            class="q-mb-sm"
          />
          <div id="reader" style="width: 100%"></div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Cancel" color="primary" v-close-popup />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>
<router-view />

<script>
import { getauth, postauth, putauth, deleteauth, ViewPrintAuth, baseurl } from 'boot/axios_request'
import { LocalStorage, SessionStorage } from 'quasar'
import { Html5Qrcode } from 'html5-qrcode'

export default {
  name: 'Pagednlist',
  data () {
    return {
      openid: '',
      baseurl: baseurl,
      login_name: '',
      authin: '0',
      pathname: 'dn/',
      pathname_previous: '',
      pathname_next: '',
      separator: 'cell',
      loading: false,
      height: '',
      table_list: [],
      viewprint_table: [],
      dn_property: {},
      bar_code: '',
      pickinglist_print_table: [],
      pickinglist_check: 0,
      warehouse_detail: {},
      customer_list: [],
      customer_list1: [],
      goodsclass_list: [],
      driver_list: [],
      customer_detail: {},
      columns: [
        { name: 'dn_code', required: true, label: this.$t('outbound.view_dn.dn_code'), align: 'left', field: 'dn_code' },
        { name: 'dn_status', label: this.$t('outbound.view_dn.dn_status'), field: 'dn_status', align: 'center' },
        { name: 'goods_type', label: 'Goods Type', field: 'goods_type', align: 'center' },
        { name: 'goods_image', label: 'Image', field: 'goods_image', align: 'center' },
        { name: 'total_weight', label: this.$t('outbound.view_dn.total_weight'), field: 'total_weight', align: 'center' },
        { name: 'total_volume', label: this.$t('outbound.view_dn.total_volume'), field: 'total_volume', align: 'center' },
        { name: 'customer', label: this.$t('outbound.view_dn.customer'), field: 'customer', align: 'center' },
        { name: 'creater', label: this.$t('creater'), field: 'creater', align: 'center' },
        { name: 'create_time', label: this.$t('createtime'), field: 'create_time', align: 'center' },
        { name: 'update_time', label: this.$t('updatetime'), field: 'update_time', align: 'center' },
        { name: 'action', label: this.$t('action'), align: 'center' }
      ],
      filter: '',
      pagination: {
        page: 1,
        rowsPerPage: '30'
      },
      newForm: false,
      options1: [],
      scan_only_mode: true,
      autofill_scan: '',
      show_autofill_scan: false,
      isEdit: false,
      listNumber: '',
      options: LocalStorage.getItem('goods_code_list'),
      driver_options: LocalStorage.getItem('driver_name_list') || [],
      newdn: { creater: '' },
      newFormData: {
        dn_code: '',
        customer: '',
        goods_code: [],
        goods_qty: [],
        goods_type: [],
        goods_image: [],
        creater: ''
      },
      pickFormData: {
        dn_code: '',
        customer: '',
        goodsData: [],
        creater: ''
      },
      goodsFormData: [],
      listNumber: 0,
      editid: 0,
      editFormData: {},
      pickedForm: false,
      pickedid: 0,
      deleteForm: false,
      deleteid: 0,
      neworderForm: false,
      neworderid: 0,
      orderreleaseForm: false,
      orderreleaseid: 0,
      viewForm: false,
      viewPLForm: false,
      viewdn: '',
      viewid: 0,
      dispatchid: 0,
      dispatchForm: false,
      dispatchFormData: {
        dn_code: '',
        driver: ''
      },
      podid: 0,
      podForm: false,
      podFormData: {
        dn_code: '',
        customer: '',
        goodsData: []
      },
      printObj: {
        id: 'printMe',
        popTitle: this.$t('outbound.dn')
      },
      printPL: {
        id: 'printPL',
        popTitle: this.$t('outbound.pickinglist')
      },
      viewImageForm: false,
      viewImageUrl: '',
      qr_image_file: null,
      current_scan_row: -1,
      error1: this.$t('baseinfo.view_customer.error1'),
      error2: this.$t('notice.valerror'),
      isError1: false,
      isError2: false,
      current: 1,
      max: 0,
      total: 0,
      paginationIpt: 1,
      inventory_warning_dialog: false,
      inventory_warning_message: '',
      liveScannerVisible: false,
      scanTarget: 'autofill_append', // autofill_append or autofill_row
      scanRowIndex: null,
      cameras: [],
      selectedCamera: null
    }
  },
  methods: {
    validate1 (val) {
      const reg = /^[1-9]\d*$/g
      const check = reg.test(val)
      if (check) {
        this.isError1 = false
      } else {
        this.isError1 = true
      }
    },
    validate2 (val1, val2) {
      const reg = /^[0-9]\d*$/g
      const check = reg.test(val1)
      if (check && val1 <= val2) {
        this.isError2 = false
      } else {
        this.isError2 = true
      }
    },
    getGoodsClassList () {
      var _this = this
      getauth('goodsclass/', {}).then(res => {
        _this.goodsclass_list = res.results.map(item => item.goods_class)
      }).catch(err => {
        _this.$q.notify({
          message: err.detail,
          icon: 'close',
          color: 'negative'
        })
      })
    },
    getList () {
      var _this = this
      if (LocalStorage.has('auth')) {
        getauth(_this.pathname + 'list/' + '?page=' + '' + _this.current, {})
          .then(res => {
            _this.table_list = []
            _this.total = res.count
            if (res.count === 0) {
              _this.max = 0
            } else {
              if (Math.ceil(res.count / 30) === 1) {
                _this.max = 0
              } else {
                _this.max = Math.ceil(res.count / 30)
              }
            }
            res.results.forEach(item => {
              item.dn_status_code = Number(item.dn_status)
              if (item.dn_status === 1) {
                item.dn_status = _this.$t('outbound.freshorder')
              } else if (item.dn_status === 2) {
                item.dn_status = _this.$t('outbound.neworder')
              } else if (item.dn_status === 3) {
                item.dn_status = _this.$t('outbound.pickstock')
              } else if (item.dn_status === 4) {
                item.dn_status = _this.$t('outbound.pickedstock')
              } else if (item.dn_status === 5) {
                item.dn_status = _this.$t('outbound.shippedstock')
              } else if (item.dn_status === 6) {
                item.dn_status = _this.$t('outbound.received')
              } else {
                item.dn_status = 'N/A'
              }
              _this.table_list.push(item)
            })
            _this.customer_list = res.customer_list
            _this.customer_list1 = res.customer_list
            _this.pathname_previous = res.previous
            _this.pathname_next = res.next
          })
          .catch(err => {
            _this.$q.notify({
              message: err.detail,
              icon: 'close',
              color: 'negative'
            })
          })
      }
    },
    changePageEnter (e) {
      if (Number(this.paginationIpt) < 1) {
        this.current = 1
        this.paginationIpt = 1
      } else if (Number(this.paginationIpt) > this.max) {
        this.current = this.max
        this.paginationIpt = this.max
      } else {
        this.current = Number(this.paginationIpt)
      }
      this.getList()
    },
    getSearchList () {
      var _this = this
      if (LocalStorage.has('auth')) {
        _this.current = 1
        _this.paginationIpt = 1
        getauth(_this.pathname + 'list/?dn_code__icontains=' + _this.filter + '&page=' + '' + _this.current, {})
          .then(res => {
            _this.table_list = []
            _this.total = res.count
            if (res.count === 0) {
              _this.max = 0
            } else {
              if (Math.ceil(res.count / 30) === 1) {
                _this.max = 0
              } else {
                _this.max = Math.ceil(res.count / 30)
              }
            }
            res.results.forEach(item => {
              item.dn_status_code = Number(item.dn_status)
              if (item.dn_status === 1) {
                item.dn_status = _this.$t('outbound.freshorder')
              } else if (item.dn_status === 2) {
                item.dn_status = _this.$t('outbound.neworder')
              } else if (item.dn_status === 3) {
                item.dn_status = _this.$t('outbound.pickstock')
              } else if (item.dn_status === 4) {
                item.dn_status = _this.$t('outbound.pickedstock')
              } else if (item.dn_status === 5) {
                item.dn_status = _this.$t('outbound.shippedstock')
              } else if (item.dn_status === 6) {
                item.dn_status = _this.$t('outbound.received')
              } else {
                item.dn_status = 'N/A'
              }
              _this.table_list.push(item)
            })
            _this.customer_list = res.customer_list
            _this.customer_list1 = res.customer_list
            _this.pathname_previous = res.previous
            _this.pathname_next = res.next
          })
          .catch(err => {
            _this.$q.notify({
              message: err.detail,
              icon: 'close',
              color: 'negative'
            })
          })
      } else {
      }
    },
    getListPrevious () {
      var _this = this
      if (LocalStorage.has('auth')) {
        getauth(_this.pathname_previous, {})
          .then(res => {
            _this.table_list = []
            res.results.forEach(item => {
              item.dn_status_code = Number(item.dn_status)
              if (item.dn_status === 1) {
                item.dn_status = _this.$t('outbound.freshorder')
              } else if (item.dn_status === 2) {
                item.dn_status = _this.$t('outbound.neworder')
              } else if (item.dn_status === 3) {
                item.dn_status = _this.$t('outbound.pickstock')
              } else if (item.dn_status === 4) {
                item.dn_status = _this.$t('outbound.pickedstock')
              } else if (item.dn_status === 5) {
                item.dn_status = _this.$t('outbound.shippedstock')
              } else if (item.dn_status === 6) {
                item.dn_status = _this.$t('outbound.received')
              } else {
                item.dn_status = 'N/A'
              }
              _this.table_list.push(item)
            })
            _this.customer_list = res.customer_list
            _this.customer_list1 = res.customer_list
            _this.pathname_previous = res.previous
            _this.pathname_next = res.next
          })
          .catch(err => {
            _this.$q.notify({
              message: err.detail,
              icon: 'close',
              color: 'negative'
            })
          })
      } else {
      }
    },
    getListNext () {
      var _this = this
      if (LocalStorage.has('auth')) {
        getauth(_this.pathname_next, {})
          .then(res => {
            _this.table_list = []
            res.results.forEach(item => {
              item.dn_status_code = Number(item.dn_status)
              if (item.dn_status === 1) {
                item.dn_status = _this.$t('outbound.freshorder')
              } else if (item.dn_status === 2) {
                item.dn_status = _this.$t('outbound.neworder')
              } else if (item.dn_status === 3) {
                item.dn_status = _this.$t('outbound.pickstock')
              } else if (item.dn_status === 4) {
                item.dn_status = _this.$t('outbound.pickedstock')
              } else if (item.dn_status === 5) {
                item.dn_status = _this.$t('outbound.shippedstock')
              } else if (item.dn_status === 6) {
                item.dn_status = _this.$t('outbound.received')
              } else {
                item.dn_status = 'N/A'
              }
              _this.table_list.push(item)
            })
            _this.customer_list = res.customer_list
            _this.customer_list1 = res.customer_list
            _this.pathname_previous = res.previous
            _this.pathname_next = res.next
          })
          .catch(err => {
            _this.$q.notify({
              message: err.detail,
              icon: 'close',
              color: 'negative'
            })
          })
      } else {
      }
    },
    reFresh () {
      var _this = this
      _this.table_list = []
      _this.getList()
    },
    newFormOpen () {
      var _this = this
      _this.isEdit = false
      _this.scan_only_mode = true
      _this.goodsDataClear()
      _this.newForm = true
      _this.newdn.creater = _this.login_name
      _this.getGoodsClassList()
      postauth(_this.pathname + 'list/', _this.newdn)
        .then(res => {
          if (!res.detail) {
            _this.newFormData.dn_code = res.dn_code
          }
        })
        .catch(err => {
          _this.$q.notify({
            message: err.detail,
            icon: 'close',
            color: 'negative'
          })
        })
    },
    newDataSubmit () {
      var _this = this
      _this.newFormData.creater = _this.login_name
      let cancelRequest = false
      if (_this.newFormData.customer !== '') {
        _this.newFormData.goods_code = []
        _this.newFormData.goods_qty = []
        _this.newFormData.goods_type = []
        _this.newFormData.goods_image = []
        let goodsDataCheck = 0
        for (let i = 0; i < _this.goodsFormData.length; i++) {
          const item = _this.goodsFormData[i]
          if (item.code !== '' && item.qty !== '') {
            if (item.qty < 1 || item.qty > 1000000) {
              cancelRequest = true
              _this.$q.notify({
                message: 'Total Quantity Must Be Between 1 and 1,000,000',
                icon: 'close',
                color: 'negative'
              })
            } else {
              _this.newFormData.goods_code.push(item.code)
              _this.newFormData.goods_qty.push(item.qty)
              _this.newFormData.goods_type.push(item.type || '')
              _this.newFormData.goods_image.push(item.image || null)
            }
            goodsDataCheck += 1
          }
        }
        if (goodsDataCheck === 0) {
          cancelRequest = true
          _this.$q.notify({
            message: 'Please Enter The Goods & Qty',
            icon: 'close',
            color: 'negative'
          })
        }
      } else {
        cancelRequest = true
        _this.$q.notify({
          message: 'Please Enter The Customer',
          icon: 'close',
          color: 'negative'
        })
      }
      if (!cancelRequest) {
        postauth(_this.pathname + 'detail/', _this.newFormData)
          .then(res => {
            _this.table_list = []
            _this.getList()
            _this.newDataCancel()
            if (res.detail === 'success') {
              _this.$q.notify({
                message: 'Success Create',
                icon: 'check',
                color: 'green'
              })
            }
          })
          .catch(err => {
            _this.$q.notify({
              message: err.detail,
              icon: 'close',
              color: 'negative'
            })
          })
      }
    },
    newDataCancel () {
      var _this = this
      _this.newForm = false
      _this.newFormData = {
        dn_code: '',
        customer: '',
        goods_code: [],
        goods_qty: [],
        goods_type: [],
        goods_image: [],
        creater: ''
      }
      _this.goodsDataClear()
    },
    goodsDataClear () {
      var _this = this
      _this.goodsFormData = [{ bin: '', code: '', qty: '', type: '', image: null, image_file: null, can_order_stock: 0 }]
    },
    addGoodsRow () {
       this.goodsFormData.push({ bin: '', code: '', qty: '', type: '', image: null, image_file: null, can_order_stock: 0 })
    },
    removeGoodsRow (index) {
       if (this.goodsFormData.length > 1) {
         this.goodsFormData.splice(index, 1)
       } else {
         this.goodsFormData[0] = { bin: '', code: '', qty: '', type: '', image: null, image_file: null, can_order_stock: 0 }
       }
    },
    editData (e) {
      var _this = this
      _this.isEdit = true
      _this.goodsDataClear()
      if (e.dn_status_code != 1) {
        _this.$q.notify({
          message: e.dn_code + ' DN Status Not ' + _this.$t('outbound.freshorder'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.newFormData.dn_code = e.dn_code
        _this.newFormData.customer = e.customer
        getauth(_this.pathname + 'detail/?dn_code=' + e.dn_code + '&max_page=1000').then(res => {
          _this.newForm = true
          _this.editid = e.id
          if (res.results.length > 0) {
             _this.goodsFormData = []
              res.results.forEach((detail) => {
                _this.goodsFormData.push({
                  code: detail.goods_code,
                  qty: detail.goods_qty,
                  type: detail.goods_type,
                  image: detail.goods_image,
                  image_file: null,
                  can_order_stock: 0
                })
                _this.fetchStock(detail.goods_code, _this.goodsFormData.length - 1)
              })
          }
        })
      }
    },
    editDataSubmit () {
      var _this = this
      _this.newFormData.creater = _this.login_name
      let cancelRequest = false
      if (_this.newFormData.customer !== '') {
        _this.newFormData.goods_code = []
        _this.newFormData.goods_qty = []
        _this.newFormData.goods_type = []
        _this.newFormData.goods_image = []
        let goodsDataCheck = 0
        for (let i = 0; i < _this.goodsFormData.length; i++) {
          const item = _this.goodsFormData[i]
          if (item.code !== '' && item.qty !== '') {
            if (item.qty < 1 || item.qty > 1000000) {
              cancelRequest = true
              _this.$q.notify({
                message: 'Total Quantity Must Be Between 1 and 1,000,000',
                icon: 'close',
                color: 'negative'
              })
            } else {
              _this.newFormData.goods_code.push(item.code)
              _this.newFormData.goods_qty.push(item.qty)
              _this.newFormData.goods_type.push(item.type || '')
              _this.newFormData.goods_image.push(item.image || null)
            }
            goodsDataCheck += 1
          }
        }
        if (goodsDataCheck === 0) {
          cancelRequest = true
          _this.$q.notify({
            message: 'Please Enter The Goods & Qty',
            icon: 'close',
            color: 'negative'
          })
        }
      } else {
        cancelRequest = true
        _this.$q.notify({
          message: 'Please Enter The Customer',
          icon: 'close',
          color: 'negative'
        })
      }
      if (!cancelRequest) {
        putauth(_this.pathname + 'detail/', _this.newFormData)
          .then(res => {
            _this.table_list = []
            _this.editDataCancel()
            _this.getList()
            if (!res.detail) {
              _this.$q.notify({
                message: 'Success Edit DN',
                icon: 'check',
                color: 'green'
              })
            }
          })
          .catch(err => {
            _this.$q.notify({
              message: err.detail,
              icon: 'close',
              color: 'negative'
            })
          })
      }
    },
    editDataCancel () {
      var _this = this
      _this.newForm = false
      _this.editid = 0
      _this.newFormData = {
        dn_code: '',
        customer: '',
        goods_code: [],
        goods_qty: [],
        goods_type: [],
        goods_image: [],
        creater: ''
      }
      _this.goodsDataClear()
    },
    deleteData (e) {
      var _this = this
      if (e.dn_status_code != 1) {
        _this.$q.notify({
          message: e.dn_code + ' DN Status Not ' + _this.$t('outbound.freshorder'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.deleteForm = true
        _this.deleteid = e.id
      }
    },
    deleteDataSubmit () {
      var _this = this
      deleteauth(_this.pathname + 'list/' + _this.deleteid + '/')
        .then(res => {
          _this.table_list = []
          _this.deleteDataCancel()
          _this.getList()
          if (!res.detail) {
            _this.$q.notify({
              message: 'Success Delete DN',
              icon: 'check',
              color: 'green'
            })
          }
        })
        .catch(err => {
          _this.$q.notify({
            message: err.detail,
            icon: 'close',
            color: 'negative'
          })
        })
    },
    deleteDataCancel () {
      var _this = this
      _this.deleteForm = false
      _this.deleteid = 0
    },
    neworderData (e) {
      var _this = this
      if (e.dn_status_code != 1) {
        _this.$q.notify({
          message: e.dn_code + ' DN Status Not ' + _this.$t('outbound.freshorder'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.neworderForm = true
        _this.neworderid = e.id
      }
    },
    onAutofillScanSubmit () {
      if (!this.autofill_scan) return
      postauth('scanner/scan/', { scan_data: this.autofill_scan }).then(res => {
        if (res.status === 'success') {
          const product = res.data.product
          const sku = product.sku || product.goods_code

          // Check if SKU already exists in form, if so just update qty
          let found = false
          for (let i = 0; i < this.goodsFormData.length; i++) {
            if (this.goodsFormData[i].code === sku) {
              this.goodsFormData[i].qty += 1
              this.fetchStock(sku, i)
              found = true
              break
            }
          }

          if (!found) {
            // Add new row if the last row is not empty
            const lastRow = this.goodsFormData[this.goodsFormData.length - 1]
            if (!lastRow || lastRow.code === '') {
              const row = lastRow || { code: '', qty: 0, type: '', image: null, image_file: null, can_order_stock: 0 }
              row.code = sku
              row.qty = 1
              row.type = product.goods_type
              row.image = product.goods_image
              if (!lastRow) {
                  this.goodsFormData.push(row)
                  this.fetchStock(sku, this.goodsFormData.length - 1)
              } else {
                  this.fetchStock(sku, this.goodsFormData.length - 1)
              }
            } else {
              this.goodsFormData.push({
                code: sku,
                qty: 1,
                type: product.goods_type,
                image: product.goods_image,
                image_file: null,
                can_order_stock: 0
              })
              this.fetchStock(sku, this.goodsFormData.length - 1)
            }
          }
          if (!this.scan_only_mode) {
              // We're already in row mode, nothing special
          } else if (this.goodsFormData.length > 0 && this.goodsFormData[0].code !== '') {
              this.scan_only_mode = false // Show details once we have scanned something
          }

          this.autofill_scan = ''
          this.$q.notify({
            message: `Added ${sku}`,
            color: 'positive',
            icon: 'check',
            position: 'top',
            timeout: 1000
          })
          this.$nextTick(() => {
            if (this.$refs.autofillScanInput) {
              this.$refs.autofillScanInput.focus()
            }
          })
        }
      }).catch(err => {
        this.$q.notify({
          message: 'Scan Error: ' + (err.detail || 'Could not identify product'),
          color: 'negative',
          icon: 'error'
        })
      })
    },
    scanRowOpen (index) {
      this.current_scan_row = index
      this.show_autofill_scan = true
      this.autofill_scan = ''
      this.$nextTick(() => {
        if (this.$refs.autofillScanInput) {
          this.$refs.autofillScanInput.focus()
        }
      })
    },
    onRowScanSubmit (index = null) {
      const rowIndex = index !== null ? index : this.current_scan_row
      if (!this.autofill_scan || rowIndex === -1) return
      postauth('scanner/scan/', { scan_data: this.autofill_scan }).then(res => {
        if (res.status === 'success') {
          const product = res.data.product
          const sku = product.sku || product.goods_code
          const row = this.goodsFormData[rowIndex]
          row.code = sku
          row.type = product.goods_type
          row.image = product.goods_image
          if (!row.qty) row.qty = 1
          this.show_autofill_scan = false
          this.autofill_scan = ''
          this.current_scan_row = -1
        }
      })
    },
    openLiveScanner (target, index = null) {
      this.scanTarget = target
      this.scanRowIndex = index
      this.liveScannerVisible = true
      this.$nextTick(() => {
        Html5Qrcode.getCameras().then(cameras => {
          this.cameras = cameras
          if (cameras && cameras.length > 0) {
            // Default to the first camera or find a back camera
            this.selectedCamera = cameras.find(c => c.label.toLowerCase().includes('back')) || cameras[0]
            this.startScanning()
          }
        }).catch(err => {
          this.$q.notify({ type: 'negative', message: 'No cameras found' })
        })
      })
    },
    startScanning () {
      this.html5QrCode = new Html5Qrcode('reader')
      const config = { fps: 10, qrbox: { width: 250, height: 250 } }
      this.html5QrCode.start(this.selectedCamera.id, config, (decodedText) => {
        this.onScanSuccess(decodedText)
      }).catch(err => {
        this.$q.notify({ type: 'negative', message: 'Camera Start Failed: ' + err })
      })
    },
    switchCamera () {
      if (this.html5QrCode && (this.html5QrCode.getState() === 2 || this.html5QrCode.getState() === 3)) {
        this.html5QrCode.stop().then(() => {
          this.startScanning()
        })
      } else {
        this.startScanning()
      }
    },
    onScanSuccess (decodedText) {
      this.liveScannerVisible = false
      if (this.scanTarget === 'autofill_append') {
        this.autofill_scan = decodedText
        this.onAutofillScanSubmit()
      } else if (this.scanTarget === 'autofill_row') {
        this.autofill_scan = decodedText
        this.onRowScanSubmit(this.scanRowIndex)
      }
    },
    closeLiveScanner () {
      if (this.html5QrCode && (this.html5QrCode.getState() === 2 || this.html5QrCode.getState() === 3)) {
        this.html5QrCode.stop().then(() => {
          this.html5QrCode.clear()
        }).catch(err => {
          console.error('Error stopping scanner:', err)
        })
      }
    },
    processQRImage (file) {
      if (!file) return
      const formData = new FormData()
      formData.append('file', file)
      postauth('scanner/scan_image/', formData).then(res => {
        if (res.status === 'success') {
          this.autofill_scan = res.data.scan_data
          this.onAutofillScanSubmit()
        }
      }).catch(err => {
        this.$q.notify({
          message: 'Image Scan Error: ' + (err.detail || 'Could not decode QR code'),
          color: 'negative',
          icon: 'error'
        })
      })
    },
    neworderDataSubmit () {
      var _this = this
      postauth(_this.pathname + 'neworder/' + _this.neworderid + '/', {})
        .then(res => {
          _this.table_list = []
          _this.neworderDataCancel()
          _this.getList()
          if (!res.detail) {
            _this.$q.notify({
              message: 'Success Confirm DN Delivery',
              icon: 'check',
              color: 'green'
            })
          }
        })
        .catch(err => {
          _this.$q.notify({
            message: err.detail,
            icon: 'close',
            color: 'negative'
          })
        })
    },
    neworderDataCancel () {
      var _this = this
      _this.neworderForm = false
      _this.neworderid = 0
    },
    orderreleaseData (e) {
      var _this = this
      if (e.dn_status_code != 2) {
        _this.$q.notify({
          message: e.dn_code + ' DN Status Not ' + _this.$t('outbound.neworder'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.orderreleaseForm = true
        _this.orderreleaseid = e.id
      }
    },
    orderreleaseAllData () {
      var _this = this
      postauth(_this.pathname + 'orderrelease/', {})
        .then(res => {
          _this.table_list = []
          _this.getList()
          if (!res.detail) {
            _this.$q.notify({
              message: 'Success Release All Order',
              icon: 'check',
              color: 'green'
            })
          }
        })
        .catch(err => {
          _this.$q.notify({
            message: err.detail,
            icon: 'close',
            color: 'negative'
          })
        })
    },
    orderreleaseDataSubmit () {
      var _this = this
      putauth(_this.pathname + 'orderrelease/' + _this.orderreleaseid + '/', {})
        .then(res => {
          _this.table_list = []
          _this.orderreleaseDataCancel()
          _this.getList()
          if (!res.detail) {
            _this.$q.notify({
              message: 'Success Release DN Code',
              icon: 'check',
              color: 'green'
            })
          }
        })
        .catch(err => {
          _this.$q.notify({
            message: err.detail,
            icon: 'close',
            color: 'negative'
          })
        })
    },
    orderreleaseDataCancel () {
      var _this = this
      _this.orderreleaseForm = false
      _this.orderreleaseid = 0
    },
    getFocus (index) {
      this.listNumber = index
    },
    setOptions (val, index) {
      const _this = this
      if (!val) {
        if (_this.goodsFormData[index]) {
          _this.goodsFormData[index].code = ''
        }
      }
      const needle = val.toLowerCase()
      getauth('goods/?goods_code__icontains=' + needle).then(res => {
        const goodscodelist = []
        for (let i = 0; i < res.results.length; i++) {
          goodscodelist.push(res.results[i].goods_code)
          if (index !== undefined && index !== null) {
            if (res.results[i].goods_code === val) {
              if (_this.goodsFormData[index]) {
                  _this.goodsFormData[index].code = val
                  _this.fetchStock(val, index)
              }
            }
          }
        }
        _this.options1 = goodscodelist
      })
    },
    fetchStock (val, index) {
      const _this = this
      if (val) {
        getauth('stock/list/?goods_code=' + val).then(res => {
          if (res.results.length > 0) {
            _this.goodsFormData[index].can_order_stock = res.results[0].can_order_stock
            _this.checkStock(index)
          }
        })
      }
    },
    checkStock (index) {
      const item = this.goodsFormData[index]
      if (item.code && item.qty > item.can_order_stock) {
        this.inventory_warning_message = this.$t('handcount.inventory_warning').replace('{qty}', item.can_order_stock)
        this.inventory_warning_dialog = true
      }
    },
    filterFn (val, update, abort) {
      if (val.length < 1) {
        abort()
        return
      }
      update(() => {
        this.options = this.options1
      })
    },
    setModel (val) {
      const _this = this
      _this.newFormData.customer = val
    },
    filterFnS (val, update, abort) {
      var _this = this
      update(() => {
        const needle = val.toLocaleLowerCase()
        const data_filter = _this.customer_list1
        _this.customer_list = data_filter.filter(v => v.toLocaleLowerCase().indexOf(needle) > -1)
      })
    },
    PrintPickingList (e) {
      var _this = this
      var QRCode = require('qrcode')
      QRCode.toDataURL(window.location.origin + '/#/scan_result?bar_code=' + e.bar_code, [
        {
          errorCorrectionLevel: 'H',
          mode: 'byte',
          version: '2',
          type: 'image/jpeg'
        }
      ])
        .then(url => {
          _this.bar_code = url
        })
        .catch(err => {
          console.error(err)
        })
      _this.viewPLForm = true
      getauth(_this.pathname + 'pickinglist/' + e.id + '/')
        .then(res => {
          _this.pickinglist_print_table = []
          _this.picklist_check = 0
          res.forEach(item => {
            if (item.picked_qty > 0) {
              _this.picklist_check += 1
            } else {
            }
          })
          _this.pickinglist_print_table = res
          _this.viewPLForm = true
        })
        .catch(err => {
          _this.$q.notify({
            message: err.detail,
            icon: 'close',
            color: 'negative'
          })
        })
    },
    pickedData (e) {
      var _this = this
      if (e.dn_status_code != 3) {
        _this.$q.notify({
          message: e.dn_code + ' DN Status Not ' + _this.$t('outbound.pickstock'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.pickFormData.dn_code = e.dn_code
        _this.pickFormData.customer = e.customer
        getauth(_this.pathname + 'pickinglist/' + e.id + '/').then(res => {
          _this.pickedForm = true
          _this.pickedid = e.id
          _this.pickFormData.goodsData = res
        })
      }
    },
    pickedDataSubmit () {
      var _this = this
      _this.pickFormData.creater = _this.login_name
      postauth(_this.pathname + 'picked/' + _this.pickedid + '/', _this.pickFormData)
        .then(res => {
          _this.table_list = []
          _this.pickedDataCancel()
          _this.getList()
          if (!res.detail) {
            _this.$q.notify({
              message: 'Success Confirm Picking List',
              icon: 'check',
              color: 'green'
            })
          }
        })
        .catch(err => {
          _this.$q.notify({
            message: err.detail,
            icon: 'close',
            color: 'negative'
          })
        })
    },
    pickedDataCancel () {
      var _this = this
      _this.pickedForm = false
      _this.pickedid = 0
      _this.pickFormData = {
        dn_code: '',
        customer: '',
        goodsData: [],
        creater: ''
      }
      _this.goodsDataClear()
    },
    viewData (e) {
      var _this = this
      ViewPrintAuth(_this.pathname + 'viewprint/' + e.id + '/').then(res => {
        _this.viewprint_table = res.dn_detail
        _this.warehouse_detail = res.warehouse_detail
        _this.customer_detail = res.customer_detail
        _this.dn_property = res.dn_property
        _this.viewdn = e.dn_code
        var QRCode = require('qrcode')
        QRCode.toDataURL(window.location.origin + '/#/scan_result?bar_code=' + e.bar_code, [
          {
            errorCorrectionLevel: 'H',
            mode: 'byte',
            version: '2',
            type: 'image/jpeg'
          }
        ])
          .then(url => {
            _this.bar_code = url
          })
          .catch(err => {
            console.error(err)
          })
        _this.viewForm = true
      })
    },
    filterFnDispatch (val, update, abort) {
      var _this = this
      update(() => {
        const needle = val.toLowerCase()
        getauth('driver/?driver_name__icontains=' + needle)
          .then(res => {
            const drivernamelist = []
            for (let i = 0; i < res.results.length; i++) {
              drivernamelist.push(res.results[i].driver_name)
            }
            LocalStorage.set('driver_name_list', drivernamelist)
            _this.driver_options = LocalStorage.getItem('driver_name_list')
            _this.$forceUpdate()
          })
          .catch(err => {
            _this.$q.notify({
              message: err.detail,
              icon: 'close',
              color: 'negative'
            })
          })
      })
    },
    DispatchDN (e) {
      var _this = this
      if (e.dn_status_code != 4) {
        _this.$q.notify({
          message: e.dn_code + ' DN Status Not ' + _this.$t('outbound.pickedstock'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.dispatchFormData.dn_code = e.dn_code
        _this.dispatchid = e.id
        _this.dispatchForm = true
        getauth('driver/?driver_name__icontains=').then(res => {
          const drivernamelist = []
          for (let i = 0; i < res.results.length; i++) {
            drivernamelist.push(res.results[i].driver_name)
          }
          _this.driver_options = drivernamelist
        })
      }
    },
    dispatchDataCancel () {
      var _this = this
      _this.dispatchFormData = { dn_code: '', driver: '' }
      _this.dispatchForm = false
    },
    dispatchDataSubmit () {
      var _this = this
      postauth(_this.pathname + 'dispatch/' + _this.dispatchid + '/', _this.dispatchFormData)
        .then(res => {
          _this.table_list = []
          _this.dispatchDataCancel()
          _this.getList()
          if (!res.detail) {
            _this.$q.notify({
              message: 'Success Dispatch',
              icon: 'check',
              color: 'green'
            })
          }
        })
        .catch(err => {
          _this.$q.notify({
            message: err.detail,
            icon: 'close',
            color: 'negative'
          })
        })
    },
    PODData (e) {
      var _this = this
      if (e.dn_status_code != 5) {
        _this.$q.notify({
          message: e.dn_code + ' DN Status Not ' + _this.$t('outbound.shippedstock'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.podFormData.dn_code = e.dn_code
        _this.podFormData.customer = e.customer
        getauth(_this.pathname + 'detail/?dn_code=' + e.dn_code).then(res => {
          _this.podForm = true
          _this.podid = e.id
          _this.podFormData.goodsData = res.results
        })
      }
    },
    PODDataCancel () {
      var _this = this
      _this.podForm = false
      _this.podid = 0
      _this.podFormData = {
        dn_code: '',
        customer: '',
        goodsData: []
      }
    },
    PODDataSubmit () {
      var _this = this
      if (!(_this.isError1 || _this.isError2)) {
        postauth(_this.pathname + 'pod/' + _this.podid + '/', _this.podFormData)
          .then(res => {
            _this.table_list = []
            _this.PODDataCancel()
            _this.getList()
            if (!res.detail) {
              _this.$q.notify({
                message: 'Success POD',
                icon: 'check',
                color: 'green'
              })
            }
          })
          .catch(err => {
            _this.$q.notify({
              message: err.detail,
              icon: 'close',
              color: 'negative'
            })
          })
      }
    },
    processImage(file, index) {
      if (!file) {
          this.goodsFormData[index].image = null;
          return;
      }
      let reader = new FileReader();
      reader.onload = (e) => {
        this.goodsFormData[index].image = e.target.result;
      };
      reader.readAsDataURL(file);
    },
    viewImage(url) {
        this.viewImageUrl = (url && (url.startsWith('http') || url.startsWith('data:'))) ? url : (baseurl + url);
        this.viewImageForm = true;
    }
  },
  created () {
    var _this = this
    if (LocalStorage.has('openid')) {
      _this.openid = LocalStorage.getItem('openid')
    } else {
      _this.openid = ''
      LocalStorage.set('openid', '')
    }
    if (LocalStorage.has('login_name')) {
      _this.login_name = LocalStorage.getItem('login_name')
    } else {
      _this.login_name = ''
      LocalStorage.set('login_name', '')
    }
    if (LocalStorage.has('auth')) {
      _this.authin = '1'
      _this.table_list = []
      _this.getList()
    } else {
      _this.authin = '0'
    }
    if (SessionStorage.has('goods_code')) {
    } else {
      SessionStorage.set('goods_code', [])
    }
    _this.getGoodsClassList()
  },
  mounted () {
    var _this = this
    if (_this.$q.platform.is.electron) {
      _this.height = String(_this.$q.screen.height - 290) + 'px'
    } else {
      _this.height = _this.$q.screen.height - 290 + '' + 'px'
    }
  },
  updated () {},
  destroyed () {}
}
</script>
