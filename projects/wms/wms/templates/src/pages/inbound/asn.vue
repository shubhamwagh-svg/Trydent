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
            <q-btn :label="$t('new scann Inbound')" icon="add" @click="newFormOpen()">
              <q-tooltip
                content-class="bg-amber text-black shadow-4"
                :offset="[10, 10]"
                content-style="font-size: 12px"
                >{{ $t("newtip") }}</q-tooltip
              >
            </q-btn>
            <q-btn
              v-show="
                $q.localStorage.getItem('staff_type') !== 'Supplier' &&
                $q.localStorage.getItem('staff_type') !== 'Customer'
              "
              :label="$t('refresh')"
              icon="refresh"
              @click="reFresh()"
            >
              <q-tooltip
                content-class="bg-amber text-black shadow-4"
                :offset="[10, 10]"
                content-style="font-size: 12px"
                >{{ $t("refreshtip") }}</q-tooltip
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
            <q-td key="asn_code" :props="props">{{ props.row.asn_code }}</q-td>
            <q-td key="asn_status" :props="props">{{
              props.row.asn_status
            }}</q-td>
            <q-td key="total_weight" :props="props">{{
              props.row.total_weight.toFixed(4)
            }}</q-td>
            <q-td key="total_volume" :props="props">{{
              props.row.total_volume.toFixed(4)
            }}</q-td>
            <q-td key="goods_type" :props="props">{{
              props.row.goods_type
            }}</q-td>
            <q-td key="goods_image" :props="props">
              <q-btn
                icon="visibility"
                flat
                round
                dense
                color="primary"
                @click="viewImage(props.row.goods_image)"
                v-if="props.row.goods_image"
              />
            </q-td>
            <q-td key="supplier" :props="props">{{ props.row.supplier }}</q-td>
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
                  content-style="font-size: 12px"
                  >{{ $t("notice.detail") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="positive"
                icon="img:statics/inbound/preloadstock.png"
                @click="preloadData(props.row)"
                v-if="props.row.asn_status_code == 1"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("confirmdelivery") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="positive"
                icon="img:statics/inbound/presortstock.png"
                @click="presortData(props.row)"
                v-if="props.row.asn_status_code == 2"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("finishloading") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="purple"
                icon="img:statics/inbound/sortstock.png"
                @click="sortedData(props.row)"
                v-if="props.row.asn_status_code == 3"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("confirmsorted") }}</q-tooltip
                >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="purple"
                icon="move_to_inbox"
                @click="putawayData(props.row)"
                v-if="props.row.asn_status_code == 4"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("movetobin") }}</q-tooltip
                 >
              </q-btn>
              <q-btn
                round
                flat
                push
                color="purple"
                icon="edit"
                @click="editData(props.row)"
                v-if="props.row.asn_status_code == 1"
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
                v-if="props.row.asn_status_code == 1"
              >
                <q-tooltip
                  content-class="bg-amber text-black shadow-4"
                  :offset="[10, 10]"
                  content-style="font-size: 12px"
                  >{{ $t("delete") }}</q-tooltip
                >
              </q-btn>
            </q-td>
            <template
              v-if="
                props.row.transportation_fee.detail &&
                props.row.transportation_fee.detail.length > 0
              "
            >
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
          <div>{{ newFormData.asn_code }}</div>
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
            <div class="text-h6 q-mt-md">Scan Goods to Create ASN</div>
            <div class="text-caption text-grey">
              Supplier will be identified automatically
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
          <div class="row justify-center q-pb-md">
            <q-btn
              flat
              dense
              color="secondary"
              icon="cloud_upload"
              label="Upload QR Image"
              @click="$refs.autofillImageInput.click()"
            />
          </div>
          <input
            type="file"
            ref="autofillImageInput"
            style="display: none"
            accept="image/*"
            @change="onAutofillImageUpload"
          />
        </q-card-section>

        <q-card-section class="q-py-sm" v-if="isEdit || !scan_only_mode">
          <q-btn
            flat
            color="primary"
            icon="qr_code_scanner"
            label="Scan to Add Product"
            class="full-width"
            @click="openLiveScanner('autofill_append')"
          />
          <q-btn
            flat
            dense
            color="secondary"
            icon="cloud_upload"
            label="Upload QR Image"
            class="full-width q-mt-xs"
            @click="$refs.autofillImageInputInternal.click()"
          />
          <input
            type="file"
            ref="autofillImageInputInternal"
            style="display: none"
            accept="image/*"
            @change="onAutofillImageUpload"
          />
        </q-card-section>

        <q-card-section
          style="max-height: 325px; width: 400px"
          class="scroll"
          v-if="isEdit || !scan_only_mode"
        >
          <q-select
            filled
            use-input
            fill-input
            hide-selected
            input-debounce="0"
            dense
            outlined
            square
            v-model="newFormData.supplier"
            :options="supplier_list"
            @filter="filterFnS"
            @input-value="setModel"
            :label="$t('baseinfo.view_supplier.supplier_name')"
            style="margin-bottom: 5px"
            :rules="[(val) => (val && val.length > 0) || error1]"
            @keyup.enter="isEdit ? editDataSubmit() : newDataSubmit()"
          >
            <template v-slot:Sno-option>
              <q-item>
                <q-item-section class="text-grey"> No Result </q-item-section>
              </q-item>
            </template>
          </q-select>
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

            <q-input
              dense
              outlined
              square
              debounce="500"
              v-model.number="item.qty"
              type="number"
              hide-bottom-space
              :label="$t('stock.view_stocklist.goods_qty')"
              style="margin-bottom: 5px"
              :rules="[ val => val && val > 0 && val <= 1000000 || '']"
              @keyup.enter="isEdit ? editDataSubmit() : newDataSubmit()"
            >
              <q-tooltip v-if="!item.qty || item.qty < 1 || item.qty > 1000000" content-class="bg-warning text-black">
                Qty must be between 1 and 1,000,000
              </q-tooltip>
              <template v-slot:before>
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
                  @keyup.enter="isEdit ? editDataSubmit() : newDataSubmit()"
                >
                  <template v-slot:no-option>
                    <q-item
                      ><q-item-section class="text-grey"
                        >No results</q-item-section
                      ></q-item
                    >
                  </template>
                  <template v-slot:append>
                    <q-icon
                      name="photo_camera"
                      @click.stop="openLiveScanner('autofill_row', index)"
                      class="cursor-pointer"
                    >
                      <q-tooltip>Scan into this row</q-tooltip>
                    </q-icon>
                    <q-icon
                      v-if="item.code"
                      name="cancel"
                      @click.stop="item.code = ''"
                      class="cursor-pointer"
                    />
                  </template>
                </q-select>
              </template>
            </q-input>
            <q-select
              dense
              outlined
              square
              v-model="item.type"
              :options="goodsclass_list"
              label="Goods Type"
              style="margin-bottom: 5px"
            />
            <q-file
              dense
              outlined
              square
              v-model="item.image_file"
              label="Goods Image"
              style="margin-bottom: 5px"
              @input="(val) => processImage(val, index)"
              accept="image/*"
            >
              <template v-slot:append>
                <q-icon name="attach_file" class="cursor-pointer"
              /></template>
            </q-file>
            <div v-if="item.image" style="margin-bottom: 5px">
              <q-img
                :src="
                  item.image.startsWith('data:') ||
                  item.image.startsWith('http')
                    ? item.image
                    : baseurl + item.image
                "
                style="width: 50px; height: 50px; object-fit: cover"
                @click="
                  viewImage(
                    item.image.startsWith('data:') ||
                      item.image.startsWith('http')
                      ? item.image
                      : baseurl + item.image
                  )
                "
                class="cursor-pointer"
              />
            </div>
          </div>
          <div style="float: left; margin-bottom: 15px">
            <q-btn flat push color="dark" icon="add" @click="addGoodsRow()">
              <q-tooltip content-class="bg-amber text-black shadow-4">{{
                $t("new")
              }}</q-tooltip>
            </q-btn>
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
    <q-dialog v-model="preloadForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ $t("confirmdelivery") }}</div>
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
            @click="preloadDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="preloadDataSubmit()">{{
            $t("submit")
          }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="presortForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ $t("finishloading") }}</div>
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
            @click="presortDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="presortDataSubmit()">{{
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
          <div>{{ viewAsn }} - ASN Details</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{ $t("index.close") }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section>
          <div class="row q-mb-md">
            <div class="col-8">
              <div class="text-h6" style="font-weight: bold">
                ASN DETAILS
              </div>
              <div class="text-subtitle1">
                ASN No: {{ asn_property.asn_code }}
              </div>
              <div class="text-subtitle1">
                Date: {{ asn_property.create_time }}
              </div>
            </div>
            <div class="col-4 text-right">
              <img :src="bar_code" style="width: 100px; height: 100px" />
            </div>
          </div>
          <q-separator />
          <div class="row q-mt-md">
            <div class="col-6">
              <div class="text-subtitle2 text-weight-bold">
                SUPPLIER (FROM):
              </div>
              <div class="text-body2">{{ supplier_detail.supplier_name }}</div>
              <div class="text-caption">
                {{ supplier_detail.supplier_city }}
                {{ supplier_detail.supplier_address }}
              </div>
              <div class="text-caption">
                Tel: {{ supplier_detail.supplier_contact }}
              </div>
            </div>
            <div class="col-6 text-right">
              <div class="text-subtitle2 text-weight-bold">RECEIVER (TO):</div>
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
          </div>
        </q-card-section>
        <q-markup-table flat bordered>
          <thead>
            <tr>
              <th class="text-left">Description</th>
              <th class="text-left">
                {{ $t("goods.view_goodslist.goods_code") }}
              </th>
              <th class="text-left pink-text">Image</th>
              <th class="text-right">Qty</th>
              <!-- <th class="text-right">
                {{ $t("inbound.view_asn.total_weight") }} (KG)
              </th> -->
              <th class="text-right">Unit Price (₹)</th>
              <th class="text-right">Amount (₹)</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="(view, index) in viewprint_table" :key="index">
              <td class="text-left">{{ view.goods_desc }}</td>
              <td class="text-left">{{ view.goods_code }}</td>
              <td class="text-left">
                <q-btn
                  v-if="view.goods_image"
                  icon="image"
                  flat
                  round
                  dense
                  color="primary"
                  @click="viewImage(view.goods_image)"
                >
                  <q-tooltip>View Item Image</q-tooltip>
                </q-btn>
                <span v-else class="text-grey text-caption">No Image</span>
              </td>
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
                  asn_property.total_cost
                    ? asn_property.total_cost.toFixed(2)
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
                  asn_property.total_cost
                    ? asn_property.total_cost.toFixed(2)
                    : "0.00"
                }}
              </td>
            </tr>
          </tbody>
        </q-markup-table>
        <div class="q-pa-md text-center text-caption text-grey">
          ASN Details from Warehouse Management System
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="putawayForm">
      <q-card class="shadow-24" style="min-width: 600px">
        <q-bar class="bg-light-blue-10 text-white rounded-borders" style="height: 50px">
          <div>{{ putaway_asn_code }} - Putaway List</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{ $t("index.close") }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section class="scroll" style="max-height: 70vh">
          <q-table
            :data="putaway_items"
            :columns="putaway_columns"
            row-key="id"
            flat
            bordered
            hide-bottom
            :pagination="{ rowsPerPage: 0 }"
          >
            <template v-slot:body-cell-action="props">
              <q-td :props="props">
                <q-btn
                  round
                  flat
                  push
                  color="purple"
                  icon="move_to_inbox"
                  @click="putawayItem(props.row)"
                >
                  <q-tooltip content-class="bg-amber text-black shadow-4">{{ $t("movetobin") }}</q-tooltip>
                </q-btn>
              </q-td>
            </template>
          </q-table>
        </q-card-section>
      </q-card>
    </q-dialog>
    <q-dialog v-model="putawayItemForm">
      <q-card class="shadow-24">
        <q-bar class="bg-light-blue-10 text-white rounded-borders" style="height: 50px">
          <div>{{ move_item_data.goods_code }} - Putaway</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip content-class="bg-amber text-black shadow-4">{{ $t("index.close") }}</q-tooltip>
          </q-btn>
        </q-bar>
        <q-card-section style="max-height: 325px; width: 400px" class="scroll">
          <q-input
            dense
            outlined
            square
            debounce="500"
            v-model.number="move_item_data.qty"
            type="number"
            hide-bottom-space
            :label="$t('stock.view_stocklist.goods_qty')"
            style="margin-bottom: 5px"
            :rules="[ val => val && val > 0 && val <= 1000000 || '']"
            @keyup.enter="MoveToBinSubmit()"
          >
            <q-tooltip v-if="!move_item_data.qty || move_item_data.qty < 1 || move_item_data.qty > 1000000" content-class="bg-warning text-black">
              Qty must be between 1 and 1,000,000
            </q-tooltip>
            <template v-slot:before>
              <q-select
                dense
                outlined
                square
                use-input
                hide-selected
                fill-input
                v-model="move_item_data.bin_name"
                :label="$t('warehouse.view_binset.bin_name')"
                :options="bin_options"
                @filter="filterFnBin"
                @keyup.enter="MoveToBinSubmit()"
                emit-value
                map-options
                option-value="bin_name"
                option-label="bin_name"
                style="width: 200px"
              >
                <template v-slot:option="scope">
                  <q-item v-bind="scope.itemProps" v-on="scope.itemEvents">
                    <q-item-section>
                      <q-item-label>{{ scope.opt.bin_name }}</q-item-label>
                      <q-item-label caption>{{ scope.opt.bin_property }}</q-item-label>
                    </q-item-section>
                  </q-item>
                </template>
                <template v-slot:no-option>
                  <q-item>
                    <q-item-section class="text-grey">No results</q-item-section>
                  </q-item>
                </template>
                <template v-if="move_item_data.bin_name" v-slot:append>
                  <q-icon name="cancel" @click.stop="move_item_data.bin_name = ''" class="cursor-pointer" />
                </template>
              </q-select>
            </template>
          </q-input>
        </q-card-section>
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn color="white" text-color="black" style="margin-right: 25px" v-close-popup>{{ $t('cancel') }}</q-btn>
          <q-btn color="primary" @click="MoveToBinSubmit()">{{ $t('submit') }}</q-btn>
        </div>
      </q-card>
    </q-dialog>
    <q-dialog v-model="sortedForm">
      <q-card class="shadow-24">
        <q-bar
          class="bg-light-blue-10 text-white rounded-borders"
          style="height: 50px"
        >
          <div>{{ sorted_list.asn_code }}</div>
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
            v-model="sorted_list.supplier"
            :label="$t('baseinfo.view_supplier.supplier_name')"
            style="margin-bottom: 5px"
          />
          <div v-for="(item, index) in sorted_list.goodsData" :key="index">
            <q-input
              dense
              outlined
              square
              bottom-slots
              type="number"
              v-model="item.goods_actual_qty"
              :label="$t('inbound.view_asn.goods_actual_qty')"
            >
              <template v-slot:append>
                {{ item.goods_code }}
              </template>
            </q-input>
          </div>
        </q-card-section>
        <div style="float: right; padding: 15px 15px 15px 0">
          <q-btn
            color="white"
            text-color="black"
            style="margin-right: 25px"
            @click="sortedDataCancel()"
            >{{ $t("cancel") }}</q-btn
          >
          <q-btn color="primary" @click="sortedDataSubmit()">{{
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

    <q-dialog v-model="receiveForm" persistent @show="$refs.scanInput.focus()">
      <q-card style="min-width: 450px" class="shadow-24">
        <q-bar class="bg-primary text-white" style="height: 50px">
          <div>{{ $t("start_receiving") }} - {{ receive_row.asn_code }}</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup>
            <q-tooltip>{{ $t("index.close") }}</q-tooltip>
          </q-btn>
        </q-bar>

        <q-card-section class="q-pa-md">
          <div class="row q-col-gutter-md">
            <!-- Scan Input -->
            <div class="col-12">
              <q-input
                ref="scanInput"
                outlined
                v-model="receive_scan"
                :label="$t('scan_data')"
                @keyup.enter="onScanSubmit"
                :loading="receive_status === 'scanning'"
                autofocus
              >
                <template v-slot:append>
                  <q-icon
                    name="photo_camera"
                    class="cursor-pointer"
                    @click="openLiveScanner('receive')"
                  >
                    <q-tooltip>Live Camera Scan</q-tooltip>
                  </q-icon>
                  <q-icon
                    name="cloud_upload"
                    class="cursor-pointer"
                    @click="$refs.imageScanInput.click()"
                  >
                    <q-tooltip>Upload QR Image</q-tooltip>
                  </q-icon>
                  <q-icon
                    name="qr_code_scanner"
                    class="cursor-pointer"
                    @click="onScanSubmit"
                  />
                </template>
              </q-input>
              <input
                type="file"
                ref="imageScanInput"
                style="display: none"
                accept="image/*"
                @change="onImageScanUpload"
              />
            </div>

            <!-- Product Details Card -->
            <div class="col-12" v-if="receive_product">
              <q-card flat bordered class="bg-grey-1">
                <q-card-section>
                  <div class="row items-center no-wrap">
                    <div class="col">
                      <div class="text-h6">
                        {{ receive_product.goods_desc }}
                      </div>
                      <div class="text-subtitle2">SKU: {{ receive_sku }}</div>
                    </div>
                    <div class="col-auto" v-if="receive_product.goods_image">
                      <q-avatar size="60px" square>
                        <img
                          :src="
                            receive_product.goods_image.startsWith('http')
                              ? receive_product.goods_image
                              : baseurl + receive_product.goods_image
                          "
                        />
                      </q-avatar>
                    </div>
                  </div>
                </q-card-section>

                <q-separator />

                <q-card-section class="q-py-sm">
                  <div class="row q-col-gutter-sm">
                    <div class="col-6">
                      <q-input
                        outlined
                        dense
                        v-model="receive_serial"
                        :label="$t('scan_serial')"
                        :rules="[
                          (val) =>
                            !receive_product.is_serialized ||
                            !!val ||
                            $t('serial_required'),
                        ]"
                      />
                    </div>
                    <div class="col-6">
                      <q-input
                        outlined
                        dense
                        type="number"
                        v-model.number="receive_qty"
                        label="Quantity"
                        :disable="receive_product.is_serialized"
                      />
                    </div>
                  </div>
                </q-card-section>
              </q-card>
            </div>

            <!-- Status Msg -->
            <div class="col-12 text-center" v-if="receive_msg">
              <q-chip
                :color="receive_status === 'error' ? 'negative' : 'positive'"
                text-color="white"
                icon="info"
              >
                {{ receive_msg }}
              </q-chip>
            </div>
          </div>
        </q-card-section>

        <q-card-actions align="right" class="q-pb-md q-px-md">
          <q-btn flat :label="$t('cancel')" v-close-popup />
          <q-btn
            color="primary"
            :label="$t('submit')"
            @click="confirmReceive"
            :disable="!receive_product"
          />
        </q-card-actions>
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
import { SessionStorage, LocalStorage } from 'quasar'
import { Html5Qrcode } from 'html5-qrcode'

export default {
  name: 'Pageasnlist',
  data () {
    return {
      openid: '',
      baseurl: baseurl,
      login_name: '',
      authin: '0',
      pathname: 'asn/',
      pathname_previous: '',
      pathname_next: '',
      separator: 'cell',
      loading: false,
      height: '',
      table_list: [],
      viewprint_table: [],
      asn_property: {},
      bar_code: '',
      warehouse_detail: {},
      supplier_list: [],
      supplier_list1: [],
      goodsclass_list: [],
      supplier_detail: {},
      columns: [
        { name: 'asn_code', required: true, label: this.$t('inbound.view_asn.asn_code'), align: 'left', field: 'asn_code' },
        { name: 'asn_status', label: this.$t('inbound.view_asn.asn_status'), field: 'asn_status', align: 'center' },
        { name: 'total_weight', label: this.$t('inbound.view_asn.total_weight'), field: 'total_weight', align: 'center' },
        { name: 'total_volume', label: this.$t('inbound.view_asn.total_volume'), field: 'total_volume', align: 'center' },
        { name: 'goods_type', label: 'Goods Type', field: 'goods_type', align: 'center' },
        { name: 'goods_image', label: 'Goods Image', field: 'goods_image', align: 'center' },
        { name: 'supplier', label: this.$t('baseinfo.view_supplier.supplier_name'), field: 'supplier', align: 'center' },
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
      options: SessionStorage.getItem('goods_code'),
      options1: [],
      isEdit: false,
      listNumber: '',
      newAsn: { creater: '' },
      newFormData: {
        asn_code: '',
        supplier: '',
        goods_code: [],
        goods_qty: [],
        goods_type: [],
        goods_image: [],
        creater: ''
      },
      goodsFormData: [],
      listNumber: 0,
      viewImageForm: false,
      viewImageUrl: '',
      editid: 0,
      editFormData: {},
      sortedForm: false,      
      sortedid: 0,
      sorted_list: {
        asn_code: '',
        supplier: '',
        goodsData: [],
        creater: ''
      },
      deleteForm: false,
      deleteid: 0,
      preloadForm: false,
      preloadid: 0,
      presortForm: false,
      presortid: 0,
      viewForm: false,
      receiveForm: false,
      receive_row: {},
      receive_scan: '',
      receive_sku: '',
      receive_serial: '',
      receive_qty: 1,
      receive_status: 'waiting', // waiting, scanning, validated, error
      receive_msg: '',
      receive_product: null,
      viewAsn: '',
      viewid: 0,
      printObj: {
        id: 'printMe',
        popTitle: this.$t('inbound.asn')
      },
      devi: window.device,
      error1: this.$t('baseinfo.view_supplier.error1'),
      goodsListData: [],
      current: 1,
      max: 0,
      total: 0,
      paginationIpt: 1,
      autofill_scan: '',
      show_autofill_scan: false,
      liveScannerVisible: false,
      scanTarget: 'receive', // receive or autofill
      cameras: [],
      selectedCamera: null,
      scan_only_mode: true,
      putawayForm: false,
      putawayItemForm: false,
      putaway_asn_code: '',
      putaway_items: [],
      putaway_columns: [
        { name: 'goods_code', label: this.$t('goods.view_goodslist.goods_code'), field: 'goods_code', align: 'left' },
        { name: 'goods_qty', label: this.$t('inbound.view_asn.goods_qty'), field: 'goods_qty', align: 'center' },
        { name: 'goods_actual_qty', label: this.$t('inbound.view_asn.goods_actual_qty'), field: 'goods_actual_qty', align: 'center' },
        { name: 'sorted_qty', label: this.$t('inbound.view_asn.sorted_qty'), field: 'sorted_qty', align: 'center' },
        { name: 'action', label: this.$t('action'), align: 'right' }
      ],
      move_item_data: {
        id: 0,
        qty: 0,
        bin_name: '',
        goods_code: '',
        asn_code: ''
      },
      bin_options: []
    }
  },
  methods: {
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
              item.asn_status_code = Number(item.asn_status)
              if (item.asn_status === 1) {
                item.asn_status = _this.$t('inbound.predeliverystock')
              } else if (item.asn_status === 2) {
                item.asn_status = _this.$t('inbound.preloadstock')
              } else if (item.asn_status === 3) {
                item.asn_status = _this.$t('inbound.presortstock')
              } else if (item.asn_status === 4) {
                item.asn_status = _this.$t('inbound.sortstock')
              } else if (item.asn_status === 5) {
                item.asn_status = _this.$t('inbound.asndone')
              } else {
                item.asn_status = 'N/A'
              }
              _this.table_list.push(item)
            })
            _this.supplier_list = res.supplier_list
            _this.supplier_list1 = res.supplier_list
            _this.pathname_previous = res.previous
            _this.pathname_next = res.next
            _this.goodsListData = res.results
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
    changePageEnter(e) {
      if (Number(this.paginationIpt) < 1) {
        this.current = 1;
        this.paginationIpt = 1;
      } else if (Number(this.paginationIpt) > this.max) {
        this.current = this.max;
        this.paginationIpt = this.max;
      } else {
        this.current = Number(this.paginationIpt);
      }
      this.getList();
    },
    getSearchList () {
      var _this = this
      if (LocalStorage.has('auth')) {
        getauth(_this.pathname + 'list/?asn_code__icontains=' + _this.filter + '&page=' + '' + _this.current, {})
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
              item.asn_status_code = Number(item.asn_status)
              if (item.asn_status === 1) {
                item.asn_status = _this.$t('inbound.predeliverystock')
              } else if (item.asn_status === 2) {
                item.asn_status = _this.$t('inbound.preloadstock')
              } else if (item.asn_status === 3) {
                item.asn_status = _this.$t('inbound.presortstock')
              } else if (item.asn_status === 4) {
                item.asn_status = _this.$t('inbound.sortstock')
              } else if (item.asn_status === 5) {
                item.asn_status = _this.$t('inbound.asndone')
              } else {
                item.asn_status = 'N/A'
              }
              _this.table_list.push(item)
            })
            _this.supplier_list = res.supplier_list
            _this.supplier_list1 = res.supplier_list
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
              item.asn_status_code = Number(item.asn_status)
              if (item.asn_status === 1) {
                item.asn_status = _this.$t('inbound.predeliverystock')
              } else if (item.asn_status === 2) {
                item.asn_status = _this.$t('inbound.preloadstock')
              } else if (item.asn_status === 3) {
                item.asn_status = _this.$t('inbound.presortstock')
              } else if (item.asn_status === 4) {
                item.asn_status = _this.$t('inbound.sortstock')
              } else if (item.asn_status === 5) {
                item.asn_status = _this.$t('inbound.asndone')
              } else {
                item.asn_status = 'N/A'
              }
              _this.table_list.push(item)
            })
            _this.supplier_list = res.supplier_list
            _this.supplier_list1 = res.supplier_list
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
              item.asn_status_code = Number(item.asn_status)
              if (item.asn_status === 1) {
                item.asn_status = _this.$t('inbound.predeliverystock')
              } else if (item.asn_status === 2) {
                item.asn_status = _this.$t('inbound.preloadstock')
              } else if (item.asn_status === 3) {
                item.asn_status = _this.$t('inbound.presortstock')
              } else if (item.asn_status === 4) {
                item.asn_status = _this.$t('inbound.sortstock')
              } else if (item.asn_status === 5) {
                item.asn_status = _this.$t('inbound.asndone')
              } else {
                item.asn_status = 'N/A'
              }
              _this.table_list.push(item)
            })
            _this.supplier_list = res.supplier_list
            _this.supplier_list1 = res.supplier_list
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
      _this.show_autofill_scan = false
      _this.scan_only_mode = true
      _this.goodsDataClear()
      _this.newForm = true
      _this.newAsn.creater = _this.login_name
      postauth(_this.pathname + 'list/', _this.newAsn)
        .then(res => {
          if (!res.detail) {
            _this.newFormData.asn_code = res.asn_code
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
      if (_this.newFormData.supplier !== '') {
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
               _this.newFormData.goods_type.push(item.type)
               _this.newFormData.goods_image.push(item.image)
               goodsDataCheck += 1
             }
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
          message: 'Please Enter The Supplier',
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
      _this.show_autofill_scan = false
      _this.newFormData = {
        asn_code: '',
        supplier: '',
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
      _this.goodsFormData = [{ code: '', qty: '', type: '', image: null, image_file: null }]
    },
    addGoodsRow () {
       this.goodsFormData.push({ code: '', qty: '', type: '', image: null, image_file: null })
    },
    removeGoodsRow (index) {
       if (this.goodsFormData.length > 1) {
         this.goodsFormData.splice(index, 1)
       } else {
         this.goodsFormData[0] = { code: '', qty: '', type: '', image: null, image_file: null }
       }
    },
    editData (e) {
      var _this = this
      _this.isEdit = true
      _this.goodsDataClear()
      if (e.asn_status_code != 1) {
        _this.$q.notify({
          message: e.asn_code + ' ASN Status Not ' + _this.$t('inbound.predeliverystock'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.newFormData.asn_code = e.asn_code
        _this.newFormData.supplier = e.supplier
        getauth(_this.pathname + 'detail/?asn_code=' + e.asn_code + '&max_page=1000').then(res => {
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
                image_file: null
              })
            })
          }
        })
      }
    },
    editDataSubmit () {
      var _this = this
      _this.newFormData.creater = _this.login_name
      let cancelRequest = false
      if (_this.newFormData.supplier !== '') {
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
               _this.newFormData.goods_type.push(item.type)
               _this.newFormData.goods_image.push(item.image)
               goodsDataCheck += 1
             }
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
          message: 'Please Enter The Supplier',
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
            if (res.detail === 'success') {
              _this.$q.notify({
                message: 'Success Edit Data',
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
        asn_code: '',
        supplier: '',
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
      if (e.asn_status_code != 1) {
        _this.$q.notify({
          message: e.asn_code + ' ASN Status Not ' + _this.$t('inbound.predeliverystock'),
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
          if (!res.data) {
            _this.$q.notify({
              message: 'Success Delete Data',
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
    universalScanOpen () {
      this.receive_row = { asn_code: '' }
      this.receiveForm = true
      this.resetReceive()
    },
    scanAutofillOpen () {
      this.show_autofill_scan = true
      this.autofill_scan = ''
      this.$nextTick(() => {
        if (this.$refs.autofillScanInput) {
          this.$refs.autofillScanInput.focus()
        }
      })
    },
    onAutofillScanSubmit () {
      if (!this.autofill_scan) return
      postauth('scanner/scan/', { scan_data: this.autofill_scan }).then(res => {
        if (res.status === 'success') {
          const product = res.data.product
          const sku = product.sku || product.goods_code
          
          // Auto-identify supplier if not yet set (for Scan-Only mode)
          if (!this.newFormData.supplier && product.goods_supplier) {
            this.newFormData.supplier = product.goods_supplier
            this.scan_only_mode = false // Show details once we have a supplier/product
          }

          // Check if SKU already exists in form, if so just update qty
          let found = false
          for (let i = 0; i < this.goodsFormData.length; i++) {
            if (this.goodsFormData[i].code === sku) {
              this.goodsFormData[i].qty += 1
              found = true
              break
            }
          }
          
          if (!found) {
            // Add new row if the last row is not empty
            const lastRow = this.goodsFormData[this.goodsFormData.length - 1]
            if (lastRow.code === '') {
              lastRow.code = sku
              lastRow.qty = 1
              lastRow.type = product.goods_type
              lastRow.image = product.goods_image
            } else {
              this.goodsFormData.push({
                code: sku,
                qty: 1,
                type: product.goods_type,
                image: product.goods_image,
                image_file: null
              })
            }
          }
          
          this.$q.notify({
            type: 'positive',
            message: 'Added: ' + sku
          })
          this.autofill_scan = ''
          if (this.show_autofill_scan) {
            this.$nextTick(() => {
                if (this.$refs.autofillScanInput) {
                this.$refs.autofillScanInput.focus()
                }
            })
          }
        } else {
          this.$q.notify({
            type: 'negative',
            message: res.detail
          })
        }
      }).catch(err => {
        this.$q.notify({
          type: 'negative',
          message: err.detail || 'Scan Error'
        })
      })
    },
    preloadData (e) {
      var _this = this
      if (e.asn_status_code != 1) {
        _this.$q.notify({
          message: e.asn_code + ' ASN Status Not ' + _this.$t('inbound.predeliverystock'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.preloadForm = true
        _this.preloadid = e.id
      }
    },
    preloadDataSubmit () {
      var _this = this
      postauth(_this.pathname + 'preload/' + _this.preloadid + '/', {})
        .then(res => {
          _this.table_list = []
          _this.preloadDataCancel()
          _this.getList()
          if (!res.detail) {
            _this.$q.notify({
              message: 'Success Confirm ASN Delivery',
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
    preloadDataCancel () {
      var _this = this
      _this.preloadForm = false
      _this.preloadid = 0
    },
    presortData (e) {
      var _this = this
      if (e.asn_status_code != 2) {
        _this.$q.notify({
          message: e.asn_code + ' ASN Status Not ' + _this.$t('inbound.preloadstock'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.presortForm = true
        _this.presortid = e.id
      }
    },
    presortDataSubmit () {
      var _this = this
      postauth(_this.pathname + 'presort/' + _this.presortid + '/', {})
        .then(res => {
          _this.table_list = []
          _this.presortDataCancel()
          _this.getList()
          if (!res.detail) {
            _this.$q.notify({
              message: 'Success Load ASN',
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
    presortDataCancel () {
      var _this = this
      _this.presortForm = false
      _this.presortid = 0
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
              }
            }
          }
        }
        _this.options1 = goodscodelist
      })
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
      _this.newFormData.supplier = val
    },
    filterFnS (val, update, abort) {
      var _this = this
      update(() => {
        const needle = val.toLocaleLowerCase()
        const data_filter = _this.supplier_list1
        _this.supplier_list = data_filter.filter(v => v.toLocaleLowerCase().indexOf(needle) > -1)
      })
    },
    sortedData (e) {
      var _this = this
      _this.goodsDataClear()
      if (e.asn_status_code != 3) {
        _this.$q.notify({
          message: e.asn_code + ' ASN Status Not ' + _this.$t('inbound.presortstock'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        _this.sorted_list.asn_code = e.asn_code
        _this.sorted_list.supplier = e.supplier
        getauth(_this.pathname + 'detail/?asn_code=' + e.asn_code).then(res => {
          _this.sortedForm = true
          _this.sortedid = e.id
          _this.sorted_list.goodsData = res.results
        })
      }
    },
    sortedDataSubmit () {
      var _this = this
      _this.sorted_list.creater = _this.login_name
      postauth(_this.pathname + 'sorted/' + _this.sortedid + '/', _this.sorted_list)
        .then(res => {
          _this.table_list = []
          _this.sortedDataCancel()
          _this.getList()
          if (!res.data) {
            _this.$q.notify({
              message: 'Success Sorted ASN',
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
    sortedDataCancel () {
      var _this = this
      _this.sortedForm = false
      _this.sortedid = 0
      _this.sorted_list = {
        asn_code: '',
        supplier: '',
        goodsData: [],
        creater: ''
      }
      _this.goodsDataClear()
    },
    viewData (e) {
      var _this = this
      ViewPrintAuth(_this.pathname + 'viewprint/' + e.id + '/').then(res => {
        _this.viewprint_table = res.asn_detail
        _this.warehouse_detail = res.warehouse_detail
        _this.supplier_detail = res.supplier_detail
        _this.asn_property = res.asn_property
        _this.viewAsn = e.asn_code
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
    processImage(file, index) {
      if (file) {
        const reader = new FileReader();
        reader.onload = (e) => {
          this.goodsFormData[index].image = e.target.result;
        };
        reader.readAsDataURL(file);
      } else {
        this.goodsFormData[index].image = null;
      }
    },
    onImageScanUpload (event) {
      const file = event.target.files[0]
      if (file) {
        const reader = new FileReader()
        reader.onload = (e) => {
          this.receive_status = 'scanning'
          postauth('scanner/scan/', { scan_image: e.target.result }).then(res => {
            if (res.status === 'success') {
               this.receive_scan = res.data.serial_no || res.data.product.sku || res.data.product.goods_code
               this.onScanSubmit()
            }
          }).catch(err => {
             this.$q.notify({ type: 'negative', message: err.detail || 'Image Decode Failed' })
             this.receive_status = 'error'
          })
        }
        reader.readAsDataURL(file)
      }
    },
    onAutofillImageUpload (event) {
      const file = event.target.files[0]
      if (file) {
        const reader = new FileReader()
        reader.onload = (e) => {
          postauth('scanner/scan/', { scan_image: e.target.result }).then(res => {
            if (res.status === 'success') {
               this.autofill_scan = res.data.serial_no || res.data.product.sku || res.data.product.goods_code
               this.onAutofillScanSubmit()
            }
          }).catch(err => {
             this.$q.notify({ type: 'negative', message: err.detail || 'Image Decode Failed' })
          })
        }
        reader.readAsDataURL(file)
      }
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
      if (this.scanTarget === 'receive') {
        this.receive_scan = decodedText
        this.onScanSubmit()
      } else if (this.scanTarget === 'autofill_append') {
        this.autofill_scan = decodedText
        this.onAutofillScanSubmit()
      } else if (this.scanTarget === 'autofill_row') {
        this.autofill_scan = decodedText
        this.onRowScanSubmit(this.scanRowIndex)
      }
    },
    onRowScanSubmit (index) {
        if (!this.autofill_scan) return
        postauth('scanner/scan/', { scan_data: this.autofill_scan }).then(res => {
            if (res.status === 'success') {
                const product = res.data.product
                const sku = product.sku || product.goods_code

                // Auto-identify supplier if not yet set
                if (!this.newFormData.supplier && product.goods_supplier) {
                    this.newFormData.supplier = product.goods_supplier
                    this.scan_only_mode = false
                }

                this.goodsFormData[index].code = sku
                this.goodsFormData[index].type = product.goods_type
                this.goodsFormData[index].image = product.goods_image
                this.$q.notify({ type: 'positive', message: 'Row Updated: ' + sku })
            }
        }).catch(err => {
            this.$q.notify({ type: 'negative', message: err.detail || 'Scan Error' })
        })
        this.autofill_scan = ''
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
    viewImage (url) {
      this.viewImageUrl = (url && (url.startsWith('http') || url.startsWith('data:'))) ? url : (baseurl + url)
      this.viewImageForm = true
    },
    startReceive (row) {
      this.receive_row = row
      this.receiveForm = true
      this.resetReceive()
    },
    resetReceive () {
      this.receive_scan = ''
      this.receive_sku = ''
      this.receive_serial = ''
      this.receive_qty = 1
      this.receive_status = 'waiting'
      this.receive_msg = ''
      this.receive_product = null
      this.$nextTick(() => {
        if (this.$refs.scanInput) {
          this.$refs.scanInput.focus()
        }
      })
    },
    onScanSubmit () {
      if (!this.receive_scan) return
      this.receive_status = 'scanning'
      
      // If we don't have an ASN code yet, try to find one
      if (!this.receive_row.asn_code) {
        getauth(this.pathname + 'list/?asn_code=' + this.receive_scan).then(res => {
           if (res.results.length > 0) {
             this.receive_row = res.results[0]
             this.receive_msg = 'ASN Found: ' + this.receive_scan
             this.receive_status = 'waiting'
             this.receive_scan = ''
             this.$q.notify({ type: 'positive', message: this.receive_msg })
           } else {
             // Not an ASN, maybe its a SKU? let's try product scan anyway
             this.productScanLookup()
           }
        }).catch(() => {
           this.productScanLookup()
        })
      } else {
        this.productScanLookup()
      }
    },
    productScanLookup () {
      postauth('scanner/scan/', { scan_data: this.receive_scan }).then(res => {
        if (res.status === 'success') {
          this.receive_product = res.data.product
          this.receive_sku = res.data.product.sku || res.data.product.goods_code
          this.receive_serial = res.data.serial_no || ''
          this.receive_status = 'validated'
          this.receive_msg = this.$t('scan_success')
          this.$q.notify({
            type: 'positive',
            message: this.receive_msg,
            position: 'top'
          })
          // Auto-confirm if not serialized or if serial is present
          if (!this.receive_product.is_serialized || this.receive_serial) {
            this.confirmReceive()
          }
        } else {
          this.receive_status = 'error'
          this.receive_msg = res.detail
          this.$q.notify({
            type: 'negative',
            message: this.receive_msg,
            position: 'top'
          })
        }
      }).catch(err => {
        this.receive_status = 'error'
        this.receive_msg = err.detail || 'Scan Error'
        this.$q.notify({
          type: 'negative',
          message: this.receive_msg,
          position: 'top'
        })
      })
    },
    confirmReceive () {
      const data = {
        asn_code: this.receive_row.asn_code,
        sku: this.receive_sku,
        serial_no: this.receive_serial,
        qty: this.receive_qty
      }
      postauth('asn/receive/', data).then(res => {
        this.$q.notify({
          type: 'positive',
          message: this.$t('receive_success'),
          position: 'top'
        })
        this.resetReceive()
        this.getList()
      }).catch(err => {
        this.$q.notify({
          type: 'negative',
          message: err.detail || 'Receive Error',
          position: 'top'
        })
      })
      },
    putawayData (e) {
      if (e.asn_status_code !== 4) {
        this.$q.notify({
          message: e.asn_code + ' ASN Status Not ' + this.$t('inbound.sortstock'),
          icon: 'close',
          color: 'negative'
        })
      } else {
        this.putaway_asn_code = e.asn_code
        getauth(this.pathname + 'detail/?asn_code=' + e.asn_code).then(res => {
          this.putaway_items = res.results.filter(item => (item.goods_actual_qty - item.sorted_qty) > 0)
          this.putawayForm = true
        })
      }
    },
    putawayItem (e) {
      this.move_item_data.id = e.id
      this.move_item_data.asn_code = this.putaway_asn_code
      this.move_item_data.goods_code = e.goods_code
      this.move_item_data.qty = e.goods_actual_qty - e.sorted_qty
      this.move_item_data.bin_name = ''
      this.putawayItemForm = true
    },
    MoveToBinSubmit () {
      if (!this.move_item_data.bin_name) {
        this.$q.notify({
          message: 'Please select a bin',
          icon: 'close',
          color: 'negative'
        })
        return
      }
      if (!this.move_item_data.id || this.move_item_data.id === 0) {
        this.$q.notify({
          message: 'Error: Item ID is missing',
          icon: 'close',
          color: 'negative'
        })
        return
      }
      postauth(this.pathname + 'movetobin/' + this.move_item_data.id + '/', this.move_item_data).then(res => {
        if (res.detail === 'success') {
          this.$q.notify({
            message: 'Putaway Success',
            icon: 'check',
            color: 'green'
          })
          this.putawayItemForm = false
          this.putawayData({ asn_code: this.putaway_asn_code, asn_status_code: 4 })
          this.getList()
        } else if (res.detail) {
          this.$q.notify({
            message: res.detail,
            icon: 'close',
            color: 'negative'
          })
        }
      }).catch(err => {
        this.$q.notify({
          message: (err.response && err.response.data && err.response.data.detail) || err.detail || 'API Error',
          icon: 'close',
          color: 'negative'
        })
      })
    },
    filterFnBin (val, update, abort) {

      const needle = val.toLowerCase()
      getauth('binset/?bin_name__icontains=' + needle).then(res => {
        update(() => {
          var binlist = []
          res.results.forEach(detail => {
            binlist.push({ bin_name: detail.bin_name, bin_property: detail.bin_property })
          })
          this.bin_options = binlist
        })
      }).catch(err => {
        this.$q.notify({
          message: err.detail,
          icon: 'close',
          color: 'negative'
        })
      })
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
