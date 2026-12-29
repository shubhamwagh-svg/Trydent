package com.opentms.repository;

import com.opentms.entity.DriverEntity;
import org.springframework.data.jpa.repository.JpaRepository;
import org.springframework.stereotype.Repository;

import java.util.Optional;

@Repository
public interface DriverRepository extends JpaRepository<DriverEntity, String> {
    Optional<DriverEntity> findByDriverCode(String driverCode);
    Optional<DriverEntity> findByLicenseNumber(String licenseNumber);
}
