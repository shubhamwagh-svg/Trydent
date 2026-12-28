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
        :columns="detail_columns"
        hide-bottom
        :pagination.sync="pagination"
        no-data-label="No data"
        :table-style="{ height: height }"
        flat
        bordered
      >
        <template v-slot:top>
          <q-btn-group push>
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
            <q-td key="goods_code" :props="props">{{
              props.row.goods_code
            }}</q-td>
            <q-td key="goods_desc" :props="props">{{
              props.row.goods_desc
            }}</q-td>
            <q-td key="goods_qty" :props="props">{{
              props.row.goods_qty
            }}</q-td>
            <q-td key="goods_actual_qty" :props="props">{{
              props.row.goods_actual_qty
            }}</q-td>
            <q-td key="goods_damage_qty" :props="props">{{
              props.row.goods_damage_qty
            }}</q-td>
            <q-td key="goods_weight" :props="props">{{
              props.row.goods_weight
            }}</q-td>
            <q-td key="available_stock" :props="props">{{
              props.row.available_stock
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
            </q-td>
          </q-tr>
        </template>
      </q-table>
    </transition>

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
  </div>
</template>

<script>
import { getauth, postauth } from "boot/axios_request";

export default {
  name: "PageReturnInspection",
  data() {
    return {
      table_list: [],
      loading: false,
      filter: "",
      separator: "cell",
      height: window.innerHeight - 250 + "px",
      pagination: { page: 1, rowsPerPage: 30 },
      detail_columns: [
        {
          name: "return_code",
          label: "Return Code",
          field: "return_code",
          align: "left",
        },
        {
          name: "goods_code",
          label: "Goods Code",
          field: "goods_code",
          align: "center",
        },
        {
          name: "goods_desc",
          label: "Description",
          field: "goods_desc",
          align: "center",
        },
        {
          name: "goods_qty",
          label: "Qty Requested",
          field: "goods_qty",
          align: "center",
        },
        {
          name: "goods_actual_qty",
          label: "Qty Received",
          field: "goods_actual_qty",
          align: "center",
        },
        {
          name: "goods_damage_qty",
          label: "Qty Damaged",
          field: "goods_damage_qty",
          align: "center",
        },
        {
          name: "goods_weight",
          label: "Weight (KG)",
          field: "goods_weight",
          align: "center",
        },
        {
          name: "available_stock",
          label: "Available Stock",
          field: "available_stock",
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
      selectedReturn: {},
      selectedDetails: [],
      putawayForm: false,
    };
  },
  methods: {
    getList() {
      this.loading = true;
      getauth(`returns/detail/?return_status__in=3,4&search=${this.filter}`).then(
        (res) => {
          this.table_list = res.results;
          this.loading = false;
        }
      );
    },
    reFresh() {
      this.filter = "";
      this.getList();
    },
    inspectionData(row) {
      postauth(`returns/inspection/${row.header_id}/`).then(() => this.getList());
    },
    putawayOpen(row) {
      this.selectedReturn = { id: row.header_id, return_code: row.return_code };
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
  },
  mounted() {
    this.getList();
  },
};
</script>
