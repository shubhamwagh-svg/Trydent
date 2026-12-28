package com.opentms.repository;

import com.opentms.entity.GateEntryEntity;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.stereotype.Repository;

@Repository
public interface GateEntryRepository extends JpaRepository<GateEntryEntity, String> {
}
