// Copyright 2020-2024 SICK AG. All rights reserved.
#pragma once

#include "IUserSet.h"
#include <memory>

namespace genistream {

class IAnyParameters;
class NodeMap;

/** \return a \ref UserSetId corresponding to the name used by GenApi */
UserSetId userSetIdFromString(const std::string& genapiName);
/** \return the name of a user set, as used in GenApi */
std::string toString(UserSetId userSet);

/**
 * Earlier camera firmware versions do not support GenICam User Sets. Before
 * trying to access them on a camera with unknown firmware it is a good idea to
 * call this function to check.
 */
bool firmwareSupportsUserSets(std::shared_ptr<IAnyParameters> cameraParameters);

/**
 * Earlier camera firmware versions do not support removal of GenICam User Sets.
 */
bool firmwareSupportsUserSetDelete(
  std::shared_ptr<IAnyParameters> cameraParameters);


/** Implementation of the \ref IUserSet interface. */
class UserSet : public IUserSet
{
public:
  /** \lowlevel Prefer using \ref ICamera::openUserSet(). */
  AVOID UserSet(std::shared_ptr<NodeMap> cameraNodeMap, UserSetId userSetId);

  UserSetId getId() const override { return mUserSetId; }
  std::string getName() const override { return toString(mUserSetId); }
  std::string getDescription() const override;
  void setDescription(const std::string& description) override;
  std::string getUserSetFirmwareVersion() const override;
  bool exists() const override;
  void load() override;
  void save() override;
  void remove() override;
  std::string retrieveFromCamera() const override;
  void useAtStartup() override;
  bool isUsedAtStartup() const override;
  bool needsMigration() const override;
  ConfigurationResult migrate() override;

private:
  void checkExistsAndMigrated(const std::string& messageSuffix) const;

private:
  std::shared_ptr<NodeMap> mCameraNodeMap;
  UserSetId mUserSetId;
};

}
