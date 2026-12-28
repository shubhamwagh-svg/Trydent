package com.opentms.repository;

import com.opentms.entity.ChallanEntity;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.stereotype.Repository;

@Repository
public interface ChallanRepository extends JpaRepository<ChallanEntity, String> {
}
