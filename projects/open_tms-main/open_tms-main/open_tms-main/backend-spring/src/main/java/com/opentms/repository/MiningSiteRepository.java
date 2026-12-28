package com.opentms.repository;

import com.opentms.entity.MiningSiteEntity;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.stereotype.Repository;

@Repository
public interface MiningSiteRepository extends JpaRepository<MiningSiteEntity, String> {
}
