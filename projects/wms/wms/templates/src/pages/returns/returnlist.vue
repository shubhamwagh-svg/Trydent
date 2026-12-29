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
        :visible-columns="visibleColumns"
        no-data-label="No data"
        :table-style="{ height: height }"
        flat
        bordered
      >
        <template v-slot:top>
          <q-btn-group push>
            <q-btn
              label="New Return"
              icon="add"
              @click="newFormOpen()"
              v-if="currentStatus === ''"
            />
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
        <q-card-section class="bg-primary text-white">
          <div class="text-h6">New Return Request</div>
        </q-card-section>
        <q-card-section class="q-pt-md">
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
    <q-dialog v-model="putawayForm">
      <q-card style="min-width: 500px">
        <q-card-section class="bg-purple text-white">
          <div class="text-h6">
            Final Inspection & Putaway: {{ selectedReturn.return_code }}
          </div>
        </q-card-section>
        <q-card-section class="scroll" style="max-height: 400px">
          <div v-if="selectedDetails.length === 0" class="text-center q-pa-md text-grey">
            No items found for this return order. Please check the return details.
          </div>
          <div
            v-for="(item, index) in selectedDetails"
            :key="index"
            class="q-mb-md border-bottom q-pb-sm"
          >
            <div class="text-subtitle2 text-weight-bold q-mb-xs">
              {{ item.goods_code }} - (Ordered: {{ item.goods_qty }}, Available: {{ item.available_stock }})
            </div>
            <div class="row q-gutter-x-sm q-mb-sm">
              <q-input
                v-model.number="item.actual_qty"
                type="number"
                label="Total Received"
                outlined
                dense
                class="col"
              />
              <q-input
                v-model.number="item.damage_qty"
                type="number"
                label="Damage Count"
                outlined
                dense
                class="col"
              />
            </div>
          </div>
        </q-card-section>
        <q-card-actions align="right" class="q-pa-md">
          <q-btn flat label="Cancel" v-close-popup />
          <q-btn
            color="purple"
            label="Complete & Update Stock"
            @click="submitPutaway()"
          />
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
  </div>
</template>

<script>
import {
  getauth,
  postauth,
  deleteauth,
  ViewPrintAuth,
} from "boot/axios_request";

export default {
  name: "PageReturnList",
  data() {
    return {
      table_list: [],
      loading: false,
      filter: "",
      separator: "cell",
      height: window.innerHeight - 250 + "px",
      pagination: { page: 1, rowsPerPage: 30 },
      columns: [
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

      // Select Lists
      customer_list: [],
      all_customers: [],
      goods_options: [],
      all_goods: [],
      dn_list: [],

      selectedReturn: {},
      selectedDetails: [],
      putawayForm: false,

      // Print Preview Data
      viewForm: false,
      viewprint_table: [],
      warehouse_detail: {},
      customer_detail: {},
      return_property: {},
      bar_code: "",
      viewReturn: "",
    };
  },
  computed: {
    currentStatus() {
      const map = {
        returnrn: "",
        returnlist: 1, // Requested
        returnarrival: 2, // Approved -> Ready for Arrival
        returninspection: 3, // Arrived -> Ready for Inspection
        returncompleted: 5, // Completed
      };
      return map[this.$route.name] || "";
    },
    visibleColumns() {
      const base = [
        "return_code",
        "return_status",
        "customer",
        "total_weight",
        "creater",
        "create_time",
      ];
      // Show action column only if not in Completed tab
      if (this.$route.name !== "returncompleted") {
        base.push("action");
      }
      return base;
    },
  },
  watch: {
    "$route.name"() {
      this.getList();
    },
  },
  methods: {
    getList() {
      this.loading = true;
      let statusFilter = this.currentStatus;
      // Special logic for Inspection tab: Show both Arrived (3) and Inspecting (4)
      if (this.$route.name === "returninspection") {
        statusFilter = "3,4";
      }

      const url = statusFilter
        ? `returns/list/?return_status__in=${statusFilter}&search=${this.filter}`
        : `returns/list/?search=${this.filter}`;

      getauth(url).then((res) => {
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
      getauth("goods/").then((res) => {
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
        }));
        this.putawayForm = true;
      });
    },
    submitPutaway() {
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
