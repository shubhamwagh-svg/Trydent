package com.opentms.repository;

import com.opentms.entity.MiningMachineryEntity;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.stereotype.Repository;

@Repository
public interface MiningMachineryRepository extends JpaRepository<MiningMachineryEntity, String> {
}
