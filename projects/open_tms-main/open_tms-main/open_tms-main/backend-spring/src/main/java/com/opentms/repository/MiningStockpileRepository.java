package com.opentms.repository;

import com.opentms.entity.MiningStockpileEntity;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.stereotype.Repository;

import java.util.Optional;

@Repository
public interface MiningStockpileRepository extends JpaRepository<MiningStockpileEntity, String> {
    Optional<MiningStockpileEntity> findByStockpileCode(String stockpileCode);
}
