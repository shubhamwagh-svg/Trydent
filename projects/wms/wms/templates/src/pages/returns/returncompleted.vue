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
            <q-td key="creater" :props="props">{{ props.row.creater }}</q-td>
            <q-td key="create_time" :props="props">{{
              props.row.create_time
            }}</q-td>
          </q-tr>
        </template>
      </q-table>
    </transition>
  </div>
</template>

<script>
import { getauth } from "boot/axios_request";

export default {
  name: "PageReturnCompleted",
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
      ],
    };
  },
  methods: {
    getList() {
      this.loading = true;
      getauth(`returns/detail/?return_status=5&search=${this.filter}`).then(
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
  },
  mounted() {
    this.getList();
  },
};
</script>
