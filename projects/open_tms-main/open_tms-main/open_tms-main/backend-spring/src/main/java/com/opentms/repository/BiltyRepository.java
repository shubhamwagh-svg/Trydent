package com.opentms.repository;

import com.opentms.entity.BiltyEntity;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.stereotype.Repository;

import java.util.Optional;

@Repository
public interface BiltyRepository extends JpaRepository<BiltyEntity, String> {
    Optional<BiltyEntity> findByBiltyNumber(String biltyNumber);
    Optional<BiltyEntity> findByLrNumber(String lrNumber);
}
