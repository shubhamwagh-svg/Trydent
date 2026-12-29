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
        :columns="header_columns"
        hide-bottom
        :pagination.sync="pagination"
        no-data-label="No data"
        :table-style="{ height: height }"
        flat
        bordered
      >
        <template v-slot:top>
          <q-btn-group push>
            <q-btn label="New Scann Return" icon="add" @click="newFormOpen()" />
            <q-btn label="Refresh" icon="refresh" @click="reFresh()" />
          </q-btn-group>
          <q-space />
          <q-input
            outlined
            rounded
            dense
            debounce="300"
            color="primary"
            v-model="filter"
            placeholder="Search"
          >
            <template v-slot:append>
              <q-icon name="search" @click="getList()" />
            </template>
          </q-input>
        </template>
        <template v-slot:body="props">
          <q-tr :props="props">
            <q-td key="return_code" :props="props">{{
              props.row.return_code
            }}</q-td>
            <q-td key="return_status" :props="props">
              <q-badge :color="getStatusColor(props.row.return_status)">
                {{ getStatusText(props.row.return_status) }}
              </q-badge>
            </q-td>
            <q-td key="customer" :props="props">{{ props.row.customer }}</q-td>
            <q-td key="total_weight" :props="props">{{
              props.row.total_weight.toFixed(4)
            }}</q-td>
            <q-td key="creater" :props="props">{{ props.row.creater }}</q-td>
            <q-td key="create_time" :props="props">{{
              props.row.create_time
            }}</q-td>
            <q-td key="action" :props="props">
              <q-btn
                round
                flat
                push
                color="green"
                icon="check_circle"
                @click="approveData(props.row)"
                v-if="props.row.return_status === 1"
              >
                <q-tooltip>Approve Return</q-tooltip>
              </q-btn>
              <q-btn
                round
                flat
                push
                color="negative"
                icon="cancel"
                @click="rejectData(props.row)"
                v-if="props.row.return_status === 1"
              >
                <q-tooltip>Reject Return</q-tooltip>
              </q-btn>
              <q-btn
                round
                flat
                push
                color="primary"
                icon="redo"
                @click="arrivalData(props.row)"
                v-if="props.row.return_status === 2"
              >
                <q-tooltip>Confirm Arrival</q-tooltip>
              </q-btn>
              <q-btn
                round
                flat
                push
                color="orange"
                icon="fact_check"
                @click="inspectionData(props.row)"
                v-if="props.row.return_status === 3"
              >
                <q-tooltip>Start Inspection</q-tooltip>
              </q-btn>
              <q-btn
                round
                flat
                push
                color="purple"
                icon="inventory"
                @click="putawayOpen(props.row)"
                v-if="props.row.return_status === 4"
              >
                <q-tooltip>Finish Putaway</q-tooltip>
              </q-btn>
              <q-btn
                round
                flat
                push
                color="info"
                icon="visibility"
                @click="viewData(props.row)"
              >
                <q-tooltip>Print Receipt</q-tooltip>
              </q-btn>
              <q-btn
                round
                flat
                push
                color="dark"
                icon="delete"
                @click="deleteData(props.row)"
                v-if="props.row.return_status === 1"
              >
                <q-tooltip>Delete</q-tooltip>
              </q-btn>
            </q-td>
          </q-tr>
        </template>
      </q-table>
    </transition>

    <!-- New Return Dialog -->
    <q-dialog v-model="newForm">
      <q-card style="min-width: 600px">
        <q-card-section class="bg-primary text-white row items-center">
          <div class="text-h6">New Return Request</div>
          <q-space />
          <q-btn
            flat
            round
            dense
            :icon="scan_only_mode ? 'list' : 'qr_code_scanner'"
            @click="scan_only_mode = !scan_only_mode"
          >
            <q-tooltip>{{
              scan_only_mode ? "Switch to Manual" : "Switch to Scan"
            }}</q-tooltip>
          </q-btn>
        </q-card-section>
        <q-card-section class="q-pt-md">
          <!-- Scan-Only Section -->
          <div
            class="column items-center justify-center q-pa-xl"
            v-if="scan_only_mode"
          >
            <q-btn
              round
              size="50px"
              color="primary"
              icon="qr_code_scanner"
              @click="openLiveScanner('dn')"
            >
              <q-tooltip>Scan Dispatch QR</q-tooltip>
            </q-btn>
            <div class="text-h6 q-mt-md">
              Scan Dispatch QR to Initiate Return
            </div>
            <div class="text-caption text-grey">
              Scan the QR code from the outbound shipment
            </div>
          </div>

          <div v-show="!scan_only_mode">
            <div class="row q-col-gutter-md q-mb-md">
              <q-select
                filled
                dense
                outlined
                v-model="newReturnData.customer"
                :options="customer_list"
                option-value="customer_name"
                option-label="customer_name"
                emit-value
                map-options
                label="Customer"
                class="col-6"
                use-input
                @filter="filterCustomer"
              />
              <q-select
                filled
                dense
                outlined
                v-model="newReturnData.original_dn_code"
                :options="dn_list"
                label="Original DN Reference"
                class="col-6"
              />
            </div>
            <q-input
              v-model="newReturnData.remark"
              label="General Remark"
              outlined
              dense
              class="q-mb-md"
            />
            <div
              v-for="(item, index) in goodsData"
              :key="index"
              class="q-mb-md border-bottom q-pb-sm"
            >
              <div class="row q-gutter-x-sm items-center">
                <q-select
                  filled
                  dense
                  outlined
                  v-model="item.goods_code"
                  :options="goods_options"
                  option-value="goods_code"
                  option-label="goods_code"
                  emit-value
                  map-options
                  label="Goods Code"
                  class="col-4"
                  use-input
                  @filter="filterGoods"
                />
                <q-input
                  v-model.number="item.goods_qty"
                  type="number"
                  label="Qty"
                  outlined
                  dense
                  class="col-2"
                />
                <q-select
                  filled
                  dense
                  outlined
                  v-model="item.reason_code"
                  :options="[
                    'Damaged',
                    'Wrong Item',
                    'Expired',
                    'Customer Rejection',
                    'Quality Issue',
                  ]"
                  label="Reason"
                  class="col-4"
                />
                <q-btn
                  icon="remove"
                  flat
                  round
                  color="negative"
                  @click="removeRow(index)"
                  v-if="goodsData.length > 1"
                  class="col-auto"
                />
              </div>
            </div>
            <q-btn
              label="Add Item"
              icon="add"
              flat
              color="primary"
              class="full-width q-mt-sm"
              @click="addRow()"
            />
          </div>
        </q-card-section>
        <q-card-actions align="right" class="q-pa-md">
          <q-btn flat label="Cancel" v-close-popup />
          <q-btn
            color="primary"
            label="Submit Return"
            @click="submitNewReturn()"
          />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Putaway Dialog -->
    <q-dialog v-model="putawayForm" persistent>
      <q-card style="min-width: 800px">
        <q-card-section class="bg-purple text-white row items-center">
          <div class="text-h6">
            {{ putawayStep === 1 ? 'Step 1: Final Inspection' : 'Step 2: Bin Allocation' }} - {{ selectedReturn.return_code }}
          </div>
          <q-space />
          <q-btn icon="close" flat round dense v-close-popup />
        </q-card-section>

        <q-card-section class="scroll" style="max-height: 600px">
          <!-- Step 1: Inspection -->
          <div v-if="putawayStep === 1">
            <div v-if="selectedDetails.length === 0" class="text-center q-pa-md text-grey">
              No items found for this return order. Please check the return details.
            </div>
            <div
              v-for="(item, index) in selectedDetails"
              :key="index"
              class="q-mb-md q-pa-md border rounded-borders"
            >
              <div class="text-subtitle1 text-weight-bold q-mb-md text-primary">
                {{ item.goods_code }} (Ordered: {{ item.goods_qty }})
              </div>
              <div class="row q-col-gutter-md">
                <div class="col-12 col-md-6">
                  <q-input
                    v-model.number="item.actual_qty"
                    type="number"
                    label="Total Received"
                    outlined
                    dense
                    bg-color="white"
                  />
                </div>
                <div class="col-12 col-md-6">
                  <q-input
                    v-model.number="item.damage_qty"
                    type="number"
                    label="Damage Count"
                    outlined
                    dense
                    bg-color="white"
                  />
                </div>
              </div>
            </div>
          </div>

          <!-- Step 2: Bin Allocation -->
          <div v-else>
            <div v-for="(item, index) in selectedDetails" :key="index" class="q-mb-lg q-pa-md border rounded-borders shadow-1">
              <div class="text-h6 q-mb-sm text-primary">{{ item.goods_code }}</div>
              <q-separator class="q-mb-md" />
              
              <!-- Good Items Allocation -->
              <div v-if="item.actual_qty - item.damage_qty > 0">
                <div class="text-subtitle2 text-green q-mb-xs">Good Quantity: {{ item.actual_qty - item.damage_qty }}</div>
                <div v-for="(gb, gIndex) in item.good_bins" :key="'g' + gIndex" class="row q-gutter-sm q-mb-md items-center">
                  <q-select
                    use-input
                    outlined
                    dense
                    v-model="gb.bin_name"
                    :options="bin_options"
                    label="Select Normal Bin"
                    class="col"
                    @filter="(val, update, abort) => filterBin(val, update, abort, 'Normal')"
                    option-label="bin_name"
                    option-value="bin_name"
                    emit-value
                    map-options
                  >
                    <template v-slot:option="scope">
                      <q-item v-bind="scope.itemProps" v-on="scope.itemEvents">
                        <q-item-section>
                          <q-item-label>{{ scope.opt.bin_name }}</q-item-label>
                          <q-item-label caption>Usage: {{ scope.opt.stock_info ? scope.opt.stock_info.capacity_usage : '0%' }} | Property: {{ scope.opt.bin_property }}</q-item-label>
                        </q-item-section>
                      </q-item>
                    </template>
                  </q-select>
                  <q-input v-model.number="gb.qty" type="number" label="Qty" outlined dense style="width: 100px" />
                  <q-btn icon="add" flat round dense color="primary" @click="addBinRow(item.good_bins)">
                    <q-tooltip>Add Split</q-tooltip>
                  </q-btn>
                  <q-btn icon="remove" flat round dense color="negative" @click="removeBinRow(item.good_bins, gIndex)" v-if="item.good_bins.length > 1">
                    <q-tooltip>Remove Split</q-tooltip>
                  </q-btn>
                </div>
              </div>

              <!-- Damage Items Allocation -->
              <div v-if="item.damage_qty > 0" class="q-mt-sm">
                <div class="text-subtitle2 text-negative q-mb-xs">Damaged Quantity: {{ item.damage_qty }}</div>
                <div v-for="(db, dIndex) in item.damage_bins" :key="'d' + dIndex" class="row q-gutter-sm q-mb-md items-center">
                  <q-select
                    use-input
                    outlined
                    dense
                    v-model="db.bin_name"
                    :options="bin_options"
                    label="Select Damage Bin"
                    class="col"
                    @filter="(val, update, abort) => filterBin(val, update, abort, 'Damage')"
                    option-label="bin_name"
                    option-value="bin_name"
                    emit-value
                    map-options
                  >
                    <template v-slot:option="scope">
                      <q-item v-bind="scope.itemProps" v-on="scope.itemEvents">
                        <q-item-section>
                          <q-item-label>{{ scope.opt.bin_name }}</q-item-label>
                          <q-item-label caption>Usage: {{ scope.opt.stock_info ? scope.opt.stock_info.capacity_usage : '0%' }} | Property: {{ scope.opt.bin_property }}</q-item-label>
                        </q-item-section>
                      </q-item>
                    </template>
                  </q-select>
                  <q-input v-model.number="db.qty" type="number" label="Qty" outlined dense style="width: 100px" />
                  <q-btn icon="add" flat round dense color="primary" @click="addBinRow(item.damage_bins)">
                    <q-tooltip>Add Split</q-tooltip>
                  </q-btn>
                  <q-btn icon="remove" flat round dense color="negative" @click="removeBinRow(item.damage_bins, dIndex)" v-if="item.damage_bins.length > 1">
                    <q-tooltip>Remove Split</q-tooltip>
                  </q-btn>
                </div>
              </div>
            </div>
          </div>
        </q-card-section>

        <q-separator />

        <q-card-actions align="right" class="q-pa-md">
          <q-btn flat label="Cancel" v-close-popup />
          <q-btn v-if="putawayStep === 1" color="primary" label="Next: Bin Allocation" @click="validateStep1" />
          <q-btn v-if="putawayStep === 2" flat label="Back" @click="putawayStep = 1" class="q-mr-sm" />
          <q-btn v-if="putawayStep === 2" color="purple" label="Complete & Update Stock" @click="submitPutaway" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Print Preview Dialog -->
    <q-dialog v-model="viewForm">
      <q-card id="printMe" style="min-width: 800px">
        <q-bar class="bg-primary text-white" style="height: 50px">
          <div>{{ viewReturn }} - Receipt Preview</div>
          <q-space />
          <q-btn dense flat icon="close" v-close-popup />
        </q-bar>
        <q-card-section>
          <div class="row q-mb-md">
            <div class="col-8">
              <div class="text-h6" style="font-weight: bold">
                RETURN RECEIPT
              </div>
              <div class="text-subtitle1">
                Receipt No: {{ return_property.return_code }}
              </div>
              <div class="text-subtitle1">
                Reference DN: {{ return_property.original_dn_code || "N/A" }}
              </div>
              <div class="text-subtitle1">
                Date: {{ return_property.create_time }}
              </div>
            </div>
            <div class="col-4 text-right">
              <img :src="bar_code" style="width: 100px; height: 100px" />
            </div>
          </div>
          <q-separator />
          <div class="row q-mt-md">
            <div class="col-6">
              <div class="text-subtitle2 text-weight-bold">CUSTOMER:</div>
              <div class="text-body2">{{ customer_detail.customer_name }}</div>
              <div class="text-caption">
                {{ customer_detail.customer_city }}
                {{ customer_detail.customer_address }}
              </div>
              <div class="text-caption">
                Tel: {{ customer_detail.customer_contact }}
              </div>
            </div>
            <div class="col-6 text-right">
              <div class="text-subtitle2 text-weight-bold">WAREHOUSE:</div>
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
              <th class="text-left">Goods Code</th>
              <th class="text-left">Reason</th>
              <th class="text-right">Requested</th>
              <th class="text-right">Actual</th>
              <th class="text-right">Damage</th>
              <th class="text-right">Price</th>
              <th class="text-right">Total</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="(view, index) in viewprint_table" :key="index">
              <td class="text-left">{{ view.goods_desc }}</td>
              <td class="text-left">{{ view.goods_code }}</td>
              <td class="text-left">{{ view.reason_code }}</td>
              <td class="text-right">{{ view.goods_qty }}</td>
              <td class="text-right">{{ view.goods_actual_qty }}</td>
              <td class="text-right">{{ view.goods_damage_qty }}</td>
              <td class="text-right">{{ view.unit_price }}</td>
              <td class="text-right">
                {{ (view.unit_price * view.goods_actual_qty).toFixed(2) }}
              </td>
            </tr>
          </tbody>
        </q-markup-table>
        <q-card-section>
          <div class="text-right q-mt-md">
            <q-btn
              color="primary"
              icon="print"
              label="Print"
              v-print="'#printMe'"
            />
          </div>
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

<script>
import {
  getauth,
  postauth,
  deleteauth,
  ViewPrintAuth,
} from "boot/axios_request";
import { Html5Qrcode } from "html5-qrcode";

export default {
  name: "PageReturnRN",
  data() {
    return {
      table_list: [],
      loading: false,
      filter: "",
      separator: "cell",
      height: window.innerHeight - 250 + "px",
      pagination: { page: 1, rowsPerPage: 30 },
      header_columns: [
        {
          name: "return_code",
          label: "Return Code",
          field: "return_code",
          align: "left",
        },
        {
          name: "return_status",
          label: "Status",
          field: "return_status",
          align: "center",
        },
        {
          name: "customer",
          label: "Customer",
          field: "customer",
          align: "center",
        },
        {
          name: "total_weight",
          label: "Weight (KG)",
          field: "total_weight",
          align: "center",
        },
        {
          name: "creater",
          label: "Creator",
          field: "creater",
          align: "center",
        },
        {
          name: "create_time",
          label: "Created At",
          field: "create_time",
          align: "center",
        },
        { name: "action", label: "Action", align: "right" },
      ],
      newForm: false,
      newReturnData: { customer: "", original_dn_code: "", remark: "" },
      goodsData: [
        { goods_code: "", goods_qty: 0, reason_code: "Customer Choice" },
      ],
      customer_list: [],
      all_customers: [],
      goods_options: [],
      all_goods: [],
      dn_list: [],
      selectedReturn: {},
      selectedDetails: [],
      putawayForm: false,
      viewForm: false,
      viewprint_table: [],
      warehouse_detail: {},
      customer_detail: {},
      return_property: {},
      bar_code: "",
      viewReturn: "",

      // Scanner State
      scan_only_mode: true,
      liveScannerVisible: false,
      scanTarget: "dn",
      cameras: [],
      selectedCamera: null,
      html5QrCode: null,
      autofill_scan: "",
      putawayStep: 1,
      bin_options: [],
    };
  },
  methods: {
    getList() {
      this.loading = true;
      getauth(`returns/list/?search=${this.filter}`).then((res) => {
        this.table_list = res.results;
        this.loading = false;
      });
    },
    reFresh() {
      this.filter = "";
      this.getList();
    },
    getInitialData() {
      getauth("customer/").then((res) => {
        this.all_customers = res.results;
        this.customer_list = res.results;
      });
      getauth("goods/?max_page=10000").then((res) => {
        this.all_goods = res.results;
        this.goods_options = res.results;
      });
      getauth("dn/list/").then((res) => {
        this.dn_list = res.results.map((dn) => dn.dn_code);
      });
    },
    filterCustomer(val, update) {
      update(() => {
        const needle = val.toLowerCase();
        this.customer_list = this.all_customers.filter(
          (v) => v.customer_name.toLowerCase().indexOf(needle) > -1
        );
      });
    },
    filterGoods(val, update) {
      update(() => {
        const needle = val.toLowerCase();
        this.goods_options = this.all_goods.filter(
          (v) => v.goods_code.toLowerCase().indexOf(needle) > -1
        );
      });
    },
    newFormOpen() {
      this.newReturnData = { customer: "", original_dn_code: "", remark: "" };
      this.goodsData = [
        { goods_code: "", goods_qty: 0, reason_code: "Customer Choice" },
      ];
      this.scan_only_mode = true;
      this.newForm = true;
    },
    addRow() {
      this.goodsData.push({
        goods_code: "",
        goods_qty: 0,
        reason_code: "Customer Choice",
      });
    },
    removeRow(index) {
      this.goodsData.splice(index, 1);
    },
    submitNewReturn() {
      if (!this.newReturnData.customer) return;
      postauth("returns/list/", this.newReturnData).then((res) => {
        if (res && res.return_code) {
          const details = {
            return_code: res.return_code,
            customer: res.customer || this.newReturnData.customer,
            goods_code: this.goodsData.map((g) => g.goods_code),
            goods_qty: this.goodsData.map((g) => g.goods_qty),
            reason_code: this.goodsData.map((g) => g.reason_code),
          };
          postauth("returns/detail/", details).then(() => {
            this.newForm = false;
            this.getList();
          });
        }
      });
    },
    approveData(row) {
      postauth(`returns/approve/${row.id}/`).then(() => this.getList());
    },
    rejectData(row) {
      postauth(`returns/reject/${row.id}/`).then(() => this.getList());
    },
    arrivalData(row) {
      postauth(`returns/arrival/${row.id}/`).then(() => this.getList());
    },
    inspectionData(row) {
      postauth(`returns/inspection/${row.id}/`).then(() => this.getList());
    },
    putawayOpen(row) {
      this.selectedReturn = row;
      getauth(`returns/detail/?return_code=${row.return_code}`).then((res) => {
        this.selectedDetails = res.results.map((d) => ({
          goods_code: d.goods_code,
          goods_qty: d.goods_qty,
          actual_qty: d.goods_qty,
          damage_qty: 0,
          available_stock: d.available_stock,
          good_bins: [{ bin_name: "", qty: d.goods_qty }],
          damage_bins: [{ bin_name: "", qty: 0 }],
        }));
        this.putawayStep = 1;
        this.putawayForm = true;
      });
    },
    validateStep1() {
      for (const item of this.selectedDetails) {
        if (item.actual_qty < 0 || item.damage_qty < 0) {
          this.$q.notify({ message: "Quantities cannot be negative", color: "negative" });
          return;
        }
        if (item.damage_qty > item.actual_qty) {
          this.$q.notify({ message: "Damage count cannot exceed total received", color: "negative" });
          return;
        }
        // Auto-adjust bin quantities for simplicity in common cases
        item.good_bins[0].qty = item.actual_qty - item.damage_qty;
        item.damage_bins[0].qty = item.damage_qty;
      }
      this.putawayStep = 2;
    },
    addBinRow(bins) {
      bins.push({ bin_name: "", qty: 0 });
    },
    removeBinRow(bins, index) {
      bins.splice(index, 1);
    },
    filterBin(val, update, abort, bin_property) {
      if (val.length < 1) {
        abort();
        return;
      }
      update(() => {
        const needle = val.toLowerCase();
        getauth(`binset/?bin_name__icontains=${needle}&bin_property=${bin_property}`).then((res) => {
          this.bin_options = res.results;
        });
      });
    },
    submitPutaway() {
      // Validate allocation
      for (const item of this.selectedDetails) {
        const allocatedGood = item.good_bins.reduce((sum, b) => sum + (b.qty || 0), 0);
        const allocatedDamage = item.damage_bins.reduce((sum, b) => sum + (b.qty || 0), 0);
        const targetGood = item.actual_qty - item.damage_qty;
        const targetDamage = item.damage_qty;

        if (targetGood > 0 && allocatedGood !== targetGood) {
          this.$q.notify({ message: `Total allocated good qty for ${item.goods_code} must be ${targetGood}`, color: "negative" });
          return;
        }
        if (targetDamage > 0 && allocatedDamage !== targetDamage) {
          this.$q.notify({ message: `Total allocated damage qty for ${item.goods_code} must be ${targetDamage}`, color: "negative" });
          return;
        }
      }

      postauth(`returns/putaway/${this.selectedReturn.id}/`, {
        goodsData: this.selectedDetails,
      }).then(() => {
        this.putawayForm = false;
        this.getList();
      });
    },
    deleteData(row) {
      deleteauth(`returns/list/${row.id}/`).then(() => this.getList());
    },
    viewData(e) {
      ViewPrintAuth(`returns/viewprint/${e.id}/`).then((res) => {
        this.viewprint_table = res.return_detail;
        this.warehouse_detail = res.warehouse_detail;
        this.customer_detail = res.customer_detail;
        this.return_property = res.return_property;
        this.viewReturn = e.return_code;
        var QRCode = require("qrcode");
        QRCode.toDataURL(
          window.location.origin + "/#/scan_result?bar_code=" + e.bar_code,
          [
            {
              errorCorrectionLevel: "H",
              mode: "byte",
              version: "2",
              type: "image/jpeg",
            },
          ]
        )
          .then((url) => {
            this.bar_code = url;
          })
          .catch((err) => {
            console.error(err);
          });
        this.viewForm = true;
      });
    },
    getStatusText(status) {
      const map = {
        1: "Requested",
        2: "Approved",
        3: "Arrived",
        4: "Inspecting",
        5: "Completed",
        6: "Rejected",
      };
      return map[status] || "Draft";
    },
    getStatusColor(status) {
      const map = {
        1: "blue",
        2: "cyan",
        3: "orange",
        4: "purple",
        5: "green",
        6: "negative",
      };
      return map[status] || "grey";
    },

    // Scanner Methods
    openLiveScanner(target) {
      this.scanTarget = target;
      this.liveScannerVisible = true;
      Html5Qrcode.getCameras()
        .then((devices) => {
          if (devices && devices.length) {
            this.cameras = devices;
            this.selectedCamera = devices[devices.length - 1]; // Default to back camera
            this.startScanning();
          }
        })
        .catch((err) => {
          console.error("Error getting cameras", err);
        });
    },
    startScanning() {
      if (this.html5QrCode) {
        this.html5QrCode.stop().then(() => {
          this.html5QrCode.clear();
          this.doStartScan();
        });
      } else {
        this.doStartScan();
      }
    },
    doStartScan() {
      this.html5QrCode = new Html5Qrcode("reader");
      const config = { fps: 10, qrbox: { width: 250, height: 250 } };
      this.html5QrCode
        .start(
          this.selectedCamera.id,
          config,
          (decodedText) => {
            this.onScanSuccess(decodedText);
          },
          (errorMessage) => {
            // parse error, ignore
          }
        )
        .catch((err) => {
          console.error("Unable to start scanning", err);
        });
    },
    switchCamera(camera) {
      this.selectedCamera = camera;
      this.startScanning();
    },
    onScanSuccess(decodedText) {
      this.liveScannerVisible = false;
      if (this.scanTarget === "dn") {
        this.autofill_scan = decodedText;
        this.onAutofillScanSubmit();
      } else if (this.scanTarget === "dn_global") {
        this.autofill_scan = decodedText;
        this.onGlobalScanSubmit();
      }
    },
    onGlobalScanSubmit() {
      if (!this.autofill_scan) return;
      this.loading = true;
      postauth("scanner/scan/", { scan_data: this.autofill_scan })
        .then((res) => {
          if (res.status === "success" && res.scan_type === "DN") {
            const dn = res.data.dn;
            const details = res.data.details;

            // 1. Create Return Header
            const headerData = {
              customer: dn.customer,
              original_dn_code: dn.dn_code,
              remark: `Auto-created from Scan: ${dn.dn_code}`,
            };
            postauth("returns/list/", headerData).then((resHeader) => {
              if (resHeader && resHeader.return_code) {
                // 2. Create Return Details
                const detailData = {
                  return_code: resHeader.return_code,
                  customer: resHeader.customer,
                  goods_code: details.map((g) => g.goods_code),
                  goods_qty: details.map((g) => g.goods_qty),
                  reason_code: details.map(() => "Customer Return"),
                };
                postauth("returns/detail/", detailData)
                  .then(() => {
                    this.$q.notify({
                      message: `Return ${resHeader.return_code} created successfully for DN ${dn.dn_code}`,
                      color: "positive",
                      icon: "check",
                    });
                    this.getList();
                  })
                  .catch((err) => {
                    this.loading = false;
                    console.error(err);
                  });
              }
            });
          } else {
            this.loading = false;
            this.$q.notify({
              message: "Invalid Dispatch QR Code",
              color: "negative",
              icon: "close",
            });
          }
        })
        .catch((err) => {
          this.loading = false;
          console.error("Scan Error", err);
        });
    },
    closeLiveScanner() {
      if (this.html5QrCode) {
        this.html5QrCode
          .stop()
          .then(() => {
            this.html5QrCode.clear();
          })
          .catch((err) => {
            console.error("Error stopping scanner", err);
          });
      }
    },
    onAutofillScanSubmit() {
      if (!this.autofill_scan) return;
      postauth("scanner/scan/", { scan_data: this.autofill_scan })
        .then((res) => {
          if (res.status === "success" && res.scan_type === "DN") {
            const dn = res.data.dn;
            const details = res.data.details;

            this.newReturnData.customer = dn.customer;
            this.newReturnData.original_dn_code = dn.dn_code;
            this.newReturnData.remark = `Auto-populated from DN: ${dn.dn_code}`;

            this.goodsData = details.map((d) => ({
              goods_code: d.goods_code,
              goods_qty: d.goods_qty,
              reason_code: "Customer Choice",
            }));

            this.scan_only_mode = false; // Show details once we have data
            this.$q.notify({
              message: `Linked to Dispatch: ${dn.dn_code}`,
              color: "positive",
              icon: "check",
              position: "top",
              timeout: 2000,
            });
          } else {
            this.$q.notify({
              message: "Invalid Dispatch QR Code",
              color: "negative",
              icon: "close",
              position: "top",
              timeout: 2000,
            });
          }
        })
        .catch((err) => {
          console.error("Scan Error", err);
          this.$q.notify({
            message: "Error identifying QR code",
            color: "negative",
            icon: "close",
            position: "top",
          });
        });
    },
  },
  mounted() {
    this.getList();
    this.getInitialData();
  },
};
</script>

<style scoped>
.border-bottom {
  border-bottom: 1px solid #eee;
}
</style>